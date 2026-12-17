namespace MmmSdk.Core.Components.Git;

/// <summary>未コミットの一覧の読み取りの結果</summary>
/// <param name="Changes">
/// 変更のあるファイルの一覧
/// 読み取れなければ null
/// </param>
/// <param name="Command">実行したコマンドの結果</param>
public sealed record GitChangesReadResult(IReadOnlyList<GitChange>? Changes, GitCommandResult Command);
