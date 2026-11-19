namespace MmmSdk.Core.Components.Notifications;

/// <summary>通知ダイアログの節 1 つ</summary>
/// <param name="SourceKey">
/// 送り元のキー。
/// 同じキーの節は新しく通知したものに入れ替わり、ほかの送り元の節は残る。
/// </param>
/// <param name="Order">
/// 並びの値
/// 小さいほど上に出る
/// </param>
/// <param name="Title">節の見出し</param>
/// <param name="Items">節の項目</param>
/// <param name="OnClicked">
/// ユーザーが節をクリックして閉じたときだけ呼ぶ処理
/// ×・Alt+F4・同じ送り元の次の通知への入れ替えでは呼ばない
/// 無ければ null
/// </param>
/// <param name="OnClosed">
/// 節が窓から無くなったときに呼ぶ処理
/// クリック・×・Alt+F4 で呼ぶ
/// 同じ送り元の次の通知への入れ替えでは呼ばない
/// 無ければ null
/// </param>
/// <remarks>
/// <para>
/// 通知の送り元 (機能)ごとに 1 つで、見出しと項目の並びを持つ。
/// </para>
/// <para>
/// 送り元が前の通知の内容を持ち越して次の節に足すときは <paramref name="OnClosed"/> で持ち越しを捨てる。
/// 捨てないと、×で閉じたあとの次の通知に、前の内容が復活する。
/// クリックでは <paramref name="OnClicked"/> のあとに呼ぶ。
/// </para>
/// </remarks>
public sealed record NotificationSection(string SourceKey, int Order, string Title, IReadOnlyList<NotificationItem> Items, Action? OnClicked = null, Action? OnClosed = null);
