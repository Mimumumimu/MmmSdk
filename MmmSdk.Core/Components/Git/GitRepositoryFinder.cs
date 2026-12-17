namespace MmmSdk.Core.Components.Git;

/// <summary>フォルダの中の Git リポジトリを探す</summary>
public static class GitRepositoryFinder
{
    /// <summary>中を調べないフォルダの名前</summary>
    /// <remarks>ビルドの出力と取り込んだ部品で、数が多く、利用者のリポジトリが置かれない。</remarks>
    private static readonly HashSet<string> SkippedNames = new(StringComparer.OrdinalIgnoreCase) { ".git", "bin", "obj", "node_modules" };

    /// <summary>下の階層の数え上げの設定</summary>
    /// <remarks>たどると同じ場所を回り続けることがあるのでリンクとジャンクションは飛ばす</remarks>
    private static readonly EnumerationOptions Options = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System,
    };

    /// <summary>フォルダの下の階層まで調べてリポジトリを返す</summary>
    /// <param name="root">調べるフォルダ</param>
    /// <param name="isExcluded">
    /// フォルダを調べないかを返す
    /// true のフォルダは下の階層も調べない
    /// </param>
    /// <param name="cancellationToken">キャンセルを監視するトークン</param>
    /// <returns>
    /// リポジトリのフォルダの一覧
    /// <paramref name="root"/> が無ければ空
    /// </returns>
    /// <remarks>
    /// <paramref name="root"/> 自体がリポジトリならそれも返す
    /// サブモジュールのようなリポジトリの中のリポジトリも返す
    /// 時間がかかることがあるので UI スレッドの外で呼ぶ。
    /// </remarks>
    public static IReadOnlyList<string> Find(string root, Func<string, bool>? isExcluded = null, CancellationToken cancellationToken = default)
    {
        var repositories = new List<string>();
        if (!Directory.Exists(root) || isExcluded?.Invoke(root) == true)
        {
            return repositories;
        }

        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var directory))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // 作業ツリーを分けたフォルダとサブモジュールでは、.git はフォルダではなくファイル
            var marker = Path.Combine(directory, ".git");
            if (Directory.Exists(marker) || PointsToGitDirectory(marker))
            {
                repositories.Add(directory);
            }

            string[] children;
            try
            {
                children = Directory.GetDirectories(directory, "*", Options);
            }
            catch (IOException)
            {
                // 調べている途中で消えたフォルダや外れたドライブは飛ばす
                continue;
            }

            foreach (var child in children)
            {
                if (!SkippedNames.Contains(Path.GetFileName(child)) && isExcluded?.Invoke(child) != true)
                {
                    pending.Push(child);
                }
            }
        }
        return repositories;
    }

    /// <summary>リンクのファイルの先があるか</summary>
    /// <param name="marker"><c>.git</c> のパス</param>
    /// <returns>指す先のフォルダがあれば true</returns>
    /// <remarks>フォルダだけを写した残りは、指す先が無いのでリポジトリにしない。</remarks>
    private static bool PointsToGitDirectory(string marker) => ReadLink(marker) is not null;

    /// <summary>リンクのファイルが指すフォルダを返す</summary>
    /// <param name="marker"><c>.git</c> のパス</param>
    /// <returns>
    /// 指す先のフォルダのフルパス
    /// ファイルでないか指す先が無ければ null
    /// </returns>
    internal static string? ReadLink(string marker)
    {
        const string Prefix = "gitdir:";
        if (!File.Exists(marker))
        {
            return null;
        }

        try
        {
            var line = File.ReadLines(marker).FirstOrDefault();
            if (line is null || !line.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return null;
            }
            var target = Path.GetFullPath(line[Prefix.Length..].Trim(), Path.GetDirectoryName(marker)!);
            return Directory.Exists(target) ? target : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
