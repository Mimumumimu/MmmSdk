namespace MmmSdk.Core.Components.Git;

/// <summary>未コミットの変更の種類</summary>
public enum GitChangeKind
{
    /// <summary>内容の変更</summary>
    Modified,

    /// <summary>追加の登録</summary>
    Added,

    /// <summary>削除</summary>
    Deleted,

    /// <summary>名前の変更</summary>
    Renamed,

    /// <summary>衝突</summary>
    Conflicted,

    /// <summary>未登録の新しいファイル</summary>
    Untracked,
}

/// <summary>未コミットの変更があるファイル</summary>
/// <param name="Kind">変更の種類</param>
/// <param name="Path">リポジトリのフォルダから見たパス</param>
public sealed record GitChange(GitChangeKind Kind, string Path);
