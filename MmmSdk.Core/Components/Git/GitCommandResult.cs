namespace MmmSdk.Core.Components.Git;

/// <summary>git のコマンドの実行結果</summary>
/// <param name="ExitCode">終了コード</param>
/// <param name="Output">標準出力</param>
/// <param name="Error">標準エラー出力</param>
/// <remarks>
/// 起動の失敗と時間切れは終了コードを -1 にして <paramref name="Error"/> に理由を入れる
/// <paramref name="Error"/> の URL に含まれるユーザー名とパスワードは伏せてある。
/// </remarks>
public sealed record GitCommandResult(int ExitCode, string Output, string Error)
{
    /// <summary>成功したか</summary>
    public bool Succeeded => ExitCode == 0;

    /// <summary>時間切れで打ち切ったか</summary>
    public bool IsTimedOut { get; init; }

    /// <summary>持ち主が違うフォルダとして git が断ったか</summary>
    /// <remarks>git の <c>safe.directory</c> の守りで、利用者が許可するまで読めない。</remarks>
    public bool IsUnsafeOwner => Error.Contains("dubious ownership", StringComparison.OrdinalIgnoreCase);
}
