namespace MmmSdk.Core.Components.Git;

/// <summary>Git リポジトリの作業ツリーを調べずに分かる状態</summary>
/// <param name="Branch">
/// 今のブランチ名
/// どのブランチにもいなければ null
/// </param>
/// <param name="Ahead">
/// リモートに送っていないコミットの数
/// 追跡するリモートのブランチが無ければ null
/// </param>
/// <param name="Behind">
/// 手元に取り込んでいないコミットの数
/// 追跡するリモートのブランチが無ければ null
/// </param>
/// <param name="LastCommitAt">
/// 最後のコミットの日時
/// コミットが無ければ null
/// </param>
/// <param name="LastCommitSubject">
/// 最後のコミットの件名
/// コミットが無ければ null
/// </param>
/// <param name="ContainingBranch">
/// どのブランチにもいないときに今のコミットを含むリモートのブランチ名
/// 決められなければ null
/// </param>
/// <param name="IsPinnedByParent">どのブランチにもいないサブモジュールで、今のコミットが親の指定と同じか。</param>
/// <remarks><paramref name="Behind"/> は最後に fetch した時点の数</remarks>
public sealed record GitRepositoryStatus(
    string? Branch,
    int? Ahead,
    int? Behind,
    DateTimeOffset? LastCommitAt,
    string? LastCommitSubject,
    string? ContainingBranch = null,
    bool IsPinnedByParent = false);
