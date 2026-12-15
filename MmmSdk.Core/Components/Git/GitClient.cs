using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using MmmSdk.Core.Components.Shells;

namespace MmmSdk.Core.Components.Git;

/// <summary>PC に入っている git.exe を使ってリポジトリを読む</summary>
/// <remarks>
/// 認証と設定は利用者がふだん使っている Git のまま。
/// 手元のファイルを変える操作と、リモートへ送る操作は持たない。
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed partial class GitClient
{
    /// <summary>git の実行ファイル名</summary>
    private const string FileName = "git.exe";

    /// <summary>手元を読むコマンドを待つ時間の上限</summary>
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromMinutes(1);

    /// <summary>fetch を待つ時間の上限</summary>
    private static readonly TimeSpan FetchTimeout = TimeSpan.FromMinutes(2);

    /// <summary>認証の入力を待つ fetch の時間の上限</summary>
    private static readonly TimeSpan PromptFetchTimeout = TimeSpan.FromMinutes(5);

    /// <summary>git.exe のフルパス</summary>
    private readonly string _path;

    /// <summary>git.exe の場所を指定して作る</summary>
    /// <param name="path">git.exe のフルパス</param>
    private GitClient(string path) => _path = path;

    /// <summary>git.exe を探して作る</summary>
    /// <returns>
    /// 見つけた git.exe を使うクライアント
    /// 見つからなければ null
    /// </returns>
    /// <remarks>
    /// PATH と Git for Windows の標準の場所を探す。
    /// ディスクへ触れるので UI スレッドの外で呼ぶ。
    /// </remarks>
    public static GitClient? Locate()
    {
        var path = ShellLocator.FindOnPath(FileName);
        if (path is null)
        {
            var installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", FileName);
            path = File.Exists(installed) ? installed : null;
        }
        return path is null ? null : new GitClient(path);
    }

    /// <summary>リポジトリの今の状態を読む</summary>
    /// <param name="directory">リポジトリのフォルダ</param>
    /// <param name="cancellationToken">キャンセルを監視するトークン</param>
    /// <returns>読み取った状態と、コマンドの結果。</returns>
    /// <remarks>
    /// 他の Git の道具と <c>index.lock</c> を取り合わないよう、任意のロックを取らずに読む。
    /// リポジトリの設定にあるコマンドが動かないように <c>core.fsmonitor</c> は切る。
    /// </remarks>
    public async Task<GitStatusReadResult> ReadStatusAsync(string directory, CancellationToken cancellationToken = default)
    {
        var status = await RunAsync(directory, ["status", "--porcelain=v2", "--branch", "-z", "--untracked-files=all"], ReadTimeout, false, cancellationToken);
        if (!status.Succeeded)
        {
            return new(null, status);
        }

        // コミットがまだ無いリポジトリでは失敗するので、結果が無いときは最後のコミットを空にする
        var log = await RunAsync(directory, ["log", "-1", "--format=%cI%x00%s"], ReadTimeout, false, cancellationToken);
        var commit = log.Succeeded ? log.Output.TrimEnd('\n').Split('\0', 2) : [];
        DateTimeOffset? committedAt = commit.Length == 2 && DateTimeOffset.TryParse(commit[0], CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;

        var state = Parse(status.Output, committedAt, commit.Length == 2 ? commit[1] : null);
        if (state.Branch is null)
        {
            state = state with
            {
                ContainingBranch = await FindContainingBranchAsync(directory, cancellationToken),
                IsPinnedByParent = await IsPinnedByParentAsync(directory, cancellationToken),
            };
        }
        return new(state, status);
    }

    /// <summary>未コミットの変更の一覧を読む</summary>
    /// <param name="directory">リポジトリのフォルダ</param>
    /// <param name="cancellationToken">キャンセルを監視するトークン</param>
    /// <returns>
    /// 変更のあるファイルの一覧
    /// 読めなければ null
    /// </returns>
    public async Task<IReadOnlyList<GitChange>?> ReadChangesAsync(string directory, CancellationToken cancellationToken = default)
    {
        var status = await RunAsync(directory, ["status", "--porcelain=v2", "-z", "--untracked-files=all"], ReadTimeout, false, cancellationToken);
        return status.Succeeded ? ParseChanges(status.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries)) : null;
    }

    /// <summary>status の出力から変更の一覧を作る</summary>
    /// <param name="entries"><c>status --porcelain=v2 -z</c> の出力を NUL で分けた項目</param>
    /// <returns>変更のあるファイルの一覧</returns>
    private static List<GitChange> ParseChanges(string[] entries)
    {
        var changes = new List<GitChange>();
        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            // パスは空白を含むので、前の欄の数だけ区切る
            switch (entry[0])
            {
                case '1':
                    var fields = entry.Split(' ', 9);
                    var kind = fields[1].Contains('D') ? GitChangeKind.Deleted
                        : fields[1].Contains('A') ? GitChangeKind.Added
                        : GitChangeKind.Modified;
                    changes.Add(new(kind, fields[8]));
                    break;
                case '2':
                    changes.Add(new(GitChangeKind.Renamed, entry.Split(' ', 10)[9]));
                    // 次の項目は元の名前
                    i++;
                    break;
                case 'u':
                    changes.Add(new(GitChangeKind.Conflicted, entry.Split(' ', 11)[10]));
                    break;
                case '?':
                    changes.Add(new(GitChangeKind.Untracked, entry[2..]));
                    break;
            }
        }
        return changes;
    }

    /// <summary>今のコミットを含むリモートのブランチを探す</summary>
    /// <param name="directory">リポジトリのフォルダ</param>
    /// <param name="cancellationToken">キャンセルを監視するトークン</param>
    /// <returns>
    /// ブランチ名
    /// 決められなければ null
    /// </returns>
    /// <remarks>
    /// 見るのは <c>origin</c> の、手元に取得済みのブランチ。
    /// 既定のブランチを優先し、次に <c>master</c> と <c>main</c>、最後にただ 1 つのブランチを選ぶ。
    /// </remarks>
    private async Task<string?> FindContainingBranchAsync(string directory, CancellationToken cancellationToken)
    {
        const string Prefix = "refs/remotes/origin/";
        var refs = await RunAsync(directory, ["for-each-ref", "--contains", "HEAD", "--format=%(refname)%00%(symref)", Prefix], ReadTimeout, false, cancellationToken);
        if (!refs.Succeeded)
        {
            return null;
        }

        var names = new List<string>();
        foreach (var line in refs.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.TrimEnd('\r').Split('\0');
            // origin/HEAD は既定のブランチを指す参照
            if (parts.Length == 2 && parts[1].StartsWith(Prefix, StringComparison.Ordinal))
            {
                return parts[1][Prefix.Length..];
            }
            names.Add(parts[0][Prefix.Length..]);
        }

        return names.Find(n => n is "master" or "main") ?? (names.Count == 1 ? names[0] : null);
    }

    /// <summary>親が指定したコミットを取り出しているか</summary>
    /// <param name="directory">リポジトリのフォルダ</param>
    /// <param name="cancellationToken">キャンセルを監視するトークン</param>
    /// <returns>サブモジュールで、今のコミットが親の指定と同じなら true。</returns>
    private async Task<bool> IsPinnedByParentAsync(string directory, CancellationToken cancellationToken)
    {
        var parent = await RunAsync(directory, ["rev-parse", "--show-superproject-working-tree"], ReadTimeout, false, cancellationToken);
        var root = parent.Output.Trim();
        if (!parent.Succeeded || root.Length == 0)
        {
            return false;
        }

        var head = await RunAsync(directory, ["rev-parse", "HEAD"], ReadTimeout, false, cancellationToken);
        var relative = Path.GetRelativePath(root, directory).Replace('\\', '/');
        var entry = await RunAsync(root, ["ls-files", "-s", "--", relative], ReadTimeout, false, cancellationToken);
        // 形は「160000 コミット 0 [タブ] パス」
        var parts = entry.Output.Split(' ', 3);
        return head.Succeeded && entry.Succeeded && parts.Length == 3 && parts[1] == head.Output.Trim();
    }

    /// <summary>リモートの更新を確かめる</summary>
    /// <param name="directory">リポジトリのフォルダ</param>
    /// <param name="allowPrompt">認証の入力画面を出してよいか</param>
    /// <param name="cancellationToken">キャンセルを監視するトークン</param>
    /// <returns>コマンドの結果</returns>
    /// <remarks>
    /// 手元のファイルは変えない。
    /// 利用者の操作でない確認では <paramref name="allowPrompt"/> を false にする。
    /// </remarks>
    public Task<GitCommandResult> FetchAsync(string directory, bool allowPrompt, CancellationToken cancellationToken = default)
        => RunAsync(directory, ["fetch", "--quiet", "--no-recurse-submodules"], allowPrompt ? PromptFetchTimeout : FetchTimeout, allowPrompt, cancellationToken);

    /// <summary>status の出力を状態にする</summary>
    /// <param name="output"><c>status --porcelain=v2 --branch -z</c> の出力</param>
    /// <param name="lastCommitAt">最後のコミットの日時</param>
    /// <param name="lastCommitSubject">最後のコミットの件名</param>
    /// <returns>リポジトリの状態</returns>
    private static GitRepositoryStatus Parse(string output, DateTimeOffset? lastCommitAt, string? lastCommitSubject)
    {
        string? branch = null;
        int? ahead = null;
        int? behind = null;

        var entries = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        foreach (var entry in entries)
        {
            if (entry.StartsWith("# branch.head ", StringComparison.Ordinal))
            {
                var head = entry["# branch.head ".Length..];
                branch = head == "(detached)" ? null : head;
            }
            else if (entry.StartsWith("# branch.ab ", StringComparison.Ordinal))
            {
                // 形は「# branch.ab +送っていない数 -取り込んでいない数」
                var parts = entry.Split(' ');
                ahead = int.Parse(parts[2].AsSpan(1), CultureInfo.InvariantCulture);
                behind = int.Parse(parts[3].AsSpan(1), CultureInfo.InvariantCulture);
            }
        }

        return new(branch, ParseChanges(entries).Count, ahead, behind, lastCommitAt, lastCommitSubject);
    }

    /// <summary>git のコマンドを実行する</summary>
    /// <param name="directory">実行するフォルダ</param>
    /// <param name="arguments">コマンドの引数</param>
    /// <param name="timeout">待つ時間の上限</param>
    /// <param name="allowPrompt">認証の入力画面を出してよいか</param>
    /// <param name="cancellationToken">キャンセルを監視するトークン</param>
    /// <returns>コマンドの結果</returns>
    private async Task<GitCommandResult> RunAsync(string directory, string[] arguments, TimeSpan timeout, bool allowPrompt, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(_path)
        {
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in (string[])["--no-optional-locks", "-c", "core.quotepath=false", "-c", "core.fsmonitor=false", .. arguments])
        {
            start.ArgumentList.Add(argument);
        }
        // 端末が無いので、端末で入力を待つと終わらない
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        if (!allowPrompt)
        {
            start.Environment["GCM_INTERACTIVE"] = "never";
            start.Environment["GIT_SSH_COMMAND"] = "ssh -o BatchMode=yes";
        }

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            // フォルダが消えた・git.exe が消えた
            return new(-1, string.Empty, ex.Message);
        }
        process.StandardInput.Close();

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            var error = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            return new(process.ExitCode, await output, HideCredentials(await error));
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            cancellationToken.ThrowIfCancellationRequested();
            return new(-1, string.Empty, "時間内に終わりませんでした。");
        }
    }

    /// <summary>URL のユーザー名とパスワードを伏せる</summary>
    /// <param name="text">元の文字列</param>
    /// <returns>伏せたあとの文字列</returns>
    private static string HideCredentials(string text) => CredentialPattern().Replace(text, "://***@");

    /// <summary>URL のユーザー名とパスワードの部分</summary>
    /// <returns>正規表現</returns>
    [GeneratedRegex(@"://[^/\s'""]+@")]
    private static partial Regex CredentialPattern();
}
