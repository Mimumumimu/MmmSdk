namespace MmmSdk.Core.Components.Git;

/// <summary>git の操作があったかを記録の更新日時で調べる</summary>
/// <remarks>
/// git を起動せずにすぐ分かる
/// コミットとファイルの追加とブランチの切り替えと push で値が変わる
/// ファイルを保存しただけでは変わらない
/// </remarks>
public static class GitChangeStamp
{
    /// <summary>リポジトリの記録の最も新しい更新日時を返す</summary>
    /// <param name="directory">リポジトリのフォルダ</param>
    /// <returns>
    /// 更新日時の値
    /// 調べられなければ null
    /// </returns>
    /// <remarks>
    /// <c>FETCH_HEAD</c> は見ない
    /// 何も届かない fetch でも書き換わるため
    /// ディスクへ触れるので UI スレッドの外で呼ぶ
    /// </remarks>
    public static long? Read(string directory)
    {
        try
        {
            var marker = Path.Combine(directory, ".git");
            var gitDirectory = Directory.Exists(marker) ? marker : GitRepositoryFinder.ReadLink(marker);
            if (gitDirectory is null)
            {
                return null;
            }

            // 作業ツリーを分けたフォルダでは、ブランチの記録は元のリポジトリにある
            var link = Path.Combine(gitDirectory, "commondir");
            var common = File.Exists(link) ? Path.GetFullPath(File.ReadAllText(link).Trim(), gitDirectory) : gitDirectory;

            // 無いファイルは、どの日時よりも古い値が返る
            var latest = new[]
            {
                Path.Combine(gitDirectory, "HEAD"),
                Path.Combine(gitDirectory, "index"),
                Path.Combine(gitDirectory, "logs", "HEAD"),
                Path.Combine(common, "packed-refs"),
                Path.Combine(common, "config"),
            }.Max(p => File.GetLastWriteTimeUtc(p).Ticks);

            // reftable 形式のリポジトリは、参照を reftable のフォルダに持つ
            foreach (var name in (string[])["refs", "reftable"])
            {
                var references = new DirectoryInfo(Path.Combine(common, name));
                if (!references.Exists)
                {
                    continue;
                }

                // フォルダの日時も見る。参照を消したときに変わるのはフォルダだけのため
                foreach (var entry in references.EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Prepend(references))
                {
                    latest = Math.Max(latest, entry.LastWriteTimeUtc.Ticks);
                }
            }
            return latest;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
