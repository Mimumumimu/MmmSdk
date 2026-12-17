namespace MmmSdk.Core.Components.Git;

/// <summary>状態の読み取りの結果</summary>
/// <param name="Status">
/// 読み取った状態
/// 読み取れなければ null
/// </param>
/// <param name="Command">最後に実行したコマンドの結果</param>
public sealed record GitStatusReadResult(GitRepositoryStatus? Status, GitCommandResult Command);
