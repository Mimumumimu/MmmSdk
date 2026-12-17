# MmmSdk

MmmSdk は、複数の WinUI 3 デスクトップアプリ ([MmmTool](https://github.com/Mimumumimu/MmmTool) など)で共有する汎用部品のライブラリです。
JSON ファイルへの保存、アプリ共通の設定ストア、ウィンドウ位置の保存、パスを開く処理、デスクトップ通知のダイアログ、確認ダイアログ・ファイル/フォルダー選択・擬似モーダル、多重起動の防止、SQL Server への接続を提供します。

アプリ固有のもの (データ構造・業務ロジック・画面)は含みません。アプリ側が SDK を参照し、SDK はアプリを参照しません。

## 主な機能

- JSON ファイルの読み書き (一時ファイル経由で置き換えるため、書き込み途中で失敗してもファイルが壊れない)
- 壊れた JSON ファイルの自動退避 (`名前.broken-yyyyMMdd-HHmmss.json` に名前を変えて残し、空として読み込む)
- PC の Git を使った、リポジトリの検索と状態の読み取り (ブランチ・未コミット・未送信・未取り込み・最後のコミット)と fetch
- アプリ共通の汎用設定ストア。キー → 任意の型の値で、1 ファイルに集約・スレッドセーフ
- ウィンドウ位置の保存・復元、画面外に出たウィンドウの判定
- URL・ファイル・フォルダー・実行ファイルを既定のアプリで開く処理と、パスの種類の判定 (環境変数の展開つき)
- デスクトップ通知のダイアログ。フォーカスを奪わない常に最前面のウィンドウで、ドラッグ移動・位置保存・クリックで閉じる・本文のリンクに対応
- 日本語の読み上げ。Windows 標準の音声合成で、読み上げ中に次を呼ぶと差し替える
- 確認ダイアログ・ファイル/フォルダー選択 (親ウィンドウを自動で決める)と、ウィンドウを親の上に擬似モーダルで出す部品
- 同一 EXE の多重起動の防止
- アプリの初期化 (XAML の読み込み)より前でも出せる標準のメッセージボックス
- エラーのログ (日付ごとのファイル)と、復旧できないエラーの処理は、ログ → ダイアログ → 終了の順。未処理の例外の最後の受け皿
- ターミナル (ConPTY でシェルを動かし、WebView2 上の xterm.js で描く画面)と、既定のシェルの決定 (PowerShell 7 → Windows PowerShell)・シェル別のコマンド作り
- ConPTY (Windows 擬似コンソール)にプロセスをつないで起動する部品 (ターミナルの土台)
- タスクトレイのアイコンと右クリックメニュー。Win32 を直接使い、メニューは自前描画でダーク/ライト対応
- 時刻の入力欄 (`TimeInputBox`で、空にもできる)・押せる領域 (`LinkArea`)・木構造の表 (`TreeGridView`)・IME のオン/オフ、添付ファイルの一時保存先の管理
- ビジュアルツリーから要素を探す処理 (コントロールのテンプレート内の要素に触るため)
- SQL Server への接続。通信の暗号化は常に必須で、SQL 認証と Windows 認証に対応する。接続の失敗は、原因ごとに画面に出せるメッセージの例外にする。別プロジェクトなので、使わないアプリには DLL が入らない

## 構成

| プロジェクト | 対象 |
| --- | --- |
| `MmmSdk.Core` | `net10.0`。WinUI に依存せず、トリミング・AOT 互換の分析を有効にしている。`Paths`(`PathOpener` / `PathTarget`)だけは Windows 前提 |
| `MmmSdk.WinUI` | `net10.0-windows10.0.19041.0`(WinUI 3) |
| `MmmSdk.Db.Sqlite` | `net10.0`。SQLite のデータベースファイルを開いて版を上げる。外部のドライバー `Microsoft.Data.Sqlite` を参照するので、トリミング・AOT 互換の分析は有効にしていない。`MmmSdk.Core` とは別のプロジェクト |
| `MmmSdk.Db.SqlServer` | `net10.0`。SQL Server への接続。外部のドライバー `Microsoft.Data.SqlClient` を参照するので、トリミング・AOT 互換の分析は有効にしていない。`MmmSdk.Core` とは別のプロジェクト |

プロジェクトは、UI の有無 (`Core` / `WinUI`)と、依存先の違い (外部のドライバーを持つ部品は `MmmSdk.Db.<製品名>` に分ける)で分けています。プロジェクトの直下は、「Components / Controls / Utilities」の 3 つの層に分けています。名前空間はフォルダーと同じです。

| 層 | 入れるもの | 探し方 |
| --- | --- | --- |
| `Components/<部品>/` | 何をするための部品かを名前で言えるもので、保存・設定・通知・トレイ・ターミナル など。その部品の型 (サービス・画面・データ・その部品専用の static や拡張メソッド・その部品の中で使うコントロール)を一式まとめて置く | やりたいことの名前 (「通知」「トレイ」「保存」)で探す |
| `Controls/` | どの部品にも属さない、XAML に置いて使う汎用のコントロール (`MmmSdk.WinUI` のみ) | XAML に置く部品はここ (部品の一部のものは、その部品のフォルダーにある) |
| `Utilities/` | どの部品にも属さない、汎用の小さな道具で、拡張メソッド・小さなヘルパー。サブフォルダーは作らず平置き | 「`Window` の拡張メソッド」「`Task` の扱い」などの道具はここ |

迷ったら「その型は、ある部品の一部か」で決めています。一部なら、その部品のフォルダーにあります。例は `ReadableJsonOptions` が `Storage`、`ScreenGeometry` が `WindowPositions`、`SettingsStoreExtensions` が `Settings`、`TerminalControl` が `Terminal`、`ThumbnailImage` が `Attachments`。`Core` と `WinUI` で同じテーマの部品は、同じフォルダー名で、`Attachments`・`Notifications` などがあります。Win32 の宣言 (`Interop/`)は `MmmSdk.WinUI` のみにあり、土台なので、層の外にあります。DI への登録 (`AddMmmSdkCore` / `AddMmmSdkWinUI`)はプロジェクトの直下です。

#### MmmSdk.Core

| 名前空間 | 内容 |
| --- | --- |
| `MmmSdk.Core.Components.Storage` | JSON ファイルの読み書き (`IJsonFileStore` / `JsonFileStore`)・共通の書式 (`ReadableJsonOptions`)・読み込み結果 (`DataLoadResult`)・読み書きの失敗 (`DataFileException`) |
| `MmmSdk.Core.Components.Settings` | 汎用設定ストア (`ISettingsStore`・拡張メソッド `SettingsStoreExtensions`)と、その先読みの起動時の準備の `SettingsStoreStartup`。ホストが、各機能の準備より先に `AddStartupTask` で登録する。JSON での実装は `MmmSdk.Core.Components.Settings.Json`(`JsonSettingsStore`) |
| `MmmSdk.Core.Components.WindowPositions` | ウィンドウ位置の保存・復元 (`IWindowPositionService` / `WindowPositionService` / `WindowPosition`)と、画面との位置関係の計算 (`ScreenGeometry` で、見えているか・作業領域に収める) |
| `MmmSdk.Core.Components.Secrets` | API キーなどの秘密を、設定ファイルとは別の場所に保存する。型は `ISecretStore` / `SecretStoreException`。Windows の資格情報マネージャーに保存する実装 (`CredentialSecretStore`)もある |
| `MmmSdk.Core.Components.Paths` | URL・ファイル・フォルダーを開く処理 (`IPathOpener` / `PathOpener` / `PathOpenException`)と種類の判定 (`PathTarget`) |
| `MmmSdk.Core.Components.TextLinks` | 文章の中の `http://`・`https://` の URL を、リンクにしてよいものだけ位置つきで見つける (`TextLinkFinder` / `TextLink`) |
| `MmmSdk.Core.Components.Holidays` | 日本の祝日の判定・名前・年ごとの一覧で、型は `JapaneseHolidays`。アプリの `Assets/Holidays/syukujitsu.csv` から読み、外へは通信しない。内閣府の「国民の祝日」の一覧を、ダウンロードしたままの形で置く。ファイルは置き換えられる。一覧にない年は、祝日にしない。出典の記載は `syukujitsu.LICENSE.txt` にある |
| `MmmSdk.Core.Components.DaysOfWeek` | 曜日フラグ `Weekdays` (月 = 1 から日 = 64 の足し算の数)と、変換・判定・表記の `WeekdaySet` で、曜日を選んでいないときと 7 つ全部のときは、どちらも毎日で、表記も「毎日」 |
| `MmmSdk.Core.Components.Notifications` | 通知の項目 (`NotificationItem`) |
| `MmmSdk.Core.Components.Git` | PC の `git.exe` で、フォルダの中のリポジトリを探す `GitRepositoryFinder` と、状態 (ファイルを調べないのですぐ返る)と未コミットの一覧 (大きいフォルダでは時間がかかる)を別々に読んで fetch する `GitClient`、git の操作があったかを `.git` の記録の日時で調べる `GitChangeStamp`。手元のファイルを変える操作と、リモートへ送る操作は持たない |
| `MmmSdk.Core.Components.Shells` | シェルの決定 (`ShellInfo` / `ShellKind` / `ShellLocator`)と、シェル別のコマンド作り・パスの変換を行う `ShellCommands`、WSL のパスの `WslPath`、ディストリビューションの `WslDistribution` |
| `MmmSdk.Core.Components.Scheduling` | アプリ全体で 1 つの定期処理の合図 (`ITicker`)・日付が変わったことの検知 (`DayChangeWatcher`)・分単位の時刻の計算 (`MinuteTime`) |
| `MmmSdk.Core.Components.Logging` | エラーログの追記 (`ErrorLog` で、ファイル名は `yyyy-MM-dd.log`) |
| `MmmSdk.Core.Components.Attachments` | 添付ファイルの一時保存先 (`AttachmentStore`) |
| `MmmSdk.Core.Components.SingleInstance` | 多重起動の防止 (`SingleInstanceGuard`) |
| `MmmSdk.Core.Components.Features` | 機能 (プラグイン)がホストへ入る口。入口は `IFeaturePlugin` で、ホストは `AddFeaturePlugin<T>(order)` で呼ぶ。`order` はサイドバー・トレイ・設定の並び順の値。機能の登録は `FeatureInfo` / `AddFeature` で、オフにできない機能は `AddAlwaysOnFeature`。どちらも、使える条件 `availableWhen` を渡せる。条件の元の値が変わったときは、`FeatureService.NotifyAvailabilityChanged` で画面に知らせる。起動時の準備は `IStartupTask` / `AddStartupTask`。オフにする前の確認は `IFeatureDisableConfirmation`。オン・オフを調べる口は `IFeatureStatus`。`FeatureService` は、状態の設定ストアへの保存・起動時の準備の実行・切り替えの通知・利用者が決めた並び順の保存を行う。並び順の保存は `SetOrderAsync` / `ResetOrderAsync` / `OrderOf` / `OrderChanged`。ホストが `AddFeatureService()` で登録する。保存が無い機能は、登録の既定値。`FeatureChangeResult` もある |
| `MmmSdk.Core.Components.Hosting` | アプリの名前・データとキャッシュのフォルダー・アイコンのパス・WebView2 の保存先を持つ型は `AppEnvironment` と `WebView2Directory`。ホストが 1 つ登録し、機能が DI から受け取る |
| `MmmSdk.Core.Utilities` | 待たずに走らせるタスクの失敗を未処理例外にする (`Forget`)・入力が止まるのを待ってから処理を 1 回だけ行う (`Debouncer`)・「最近使った順」のリストの操作 (`AddRecent`)・ファイルの大きさの表記 (`FileSizeFormatter`)・選んだ日付を、選んだ日の間だけ覚える (`RememberedDate`)・差分の読み出しの基準の時刻 (`ChangeWatermark`)・扱い済みの更新の記録 (`SeenChanges<TKey>`) |
| `MmmSdk.Core` | DI への登録 (`AddMmmSdkCore`) |

#### MmmSdk.WinUI

| 名前空間 | 内容 |
| --- | --- |
| `MmmSdk.WinUI.Components.Notifications` | 通知ダイアログ (`INotificationDialogService` / `NotificationDialogService`・`NotificationWindow`・`NotificationWindowViewModel`) |
| `MmmSdk.WinUI.Components.TextLinks` | `TextBlock` に出す文章の URL をリンクにする添付プロパティ `LinkedText`。押したときの処理は、渡したコマンドが行う |
| `MmmSdk.WinUI.Components.Dialogs` | 確認ダイアログ (`IDialogService`)・親の決定 (`IDialogHost` で、実装は `DialogService`)・ファイル/フォルダー選択 (`IFilePickerService` / `IFolderPickerService` で、複数選択・保存先の選択を含む)・同じ名前のファイルがあるときの確認 (`AskFileConflictAsync`) |
| `MmmSdk.WinUI.Components.Clipboards` | クリップボードのテキストの読み書き (`IClipboardService` / `ClipboardService`)・載っている中身の種類の判定 (`ClipboardFormats`) |
| `MmmSdk.WinUI.Components.Speech` | テキストを日本語の音声で読み上げる (`ISpeechService` / `SpeechService` で、Windows 標準の音声合成を使う) |
| `MmmSdk.WinUI.Components.Audio` | 無音を流し続けて、音声機器が休止するのを防ぐ (`IAudioKeepAlive` / `AudioKeepAlive` で、`AudioGraph` を使う) |
| `MmmSdk.WinUI.Components.Windowing` | ウィンドウを親の上に擬似モーダルで出す (`PseudoModal`)・位置と大きさの自動保存 (`WindowBoundsKeeper`) |
| `MmmSdk.WinUI.Components.Pages` | 機能 (プラグイン)がサイドバーのページと設定の部品を登録する口 (`AddNavigationPage` / `AddNavigationChildPage` / `AddSettingsSection`・`NavigationPage` / `SettingsSection`)・ページの後始末 (`IReleasablePage`)・別のウィンドウへ移すとき画面だけを作り直して状態を引き継ぐ口 (`IHandoverPage`)・ホストが作ったページを調べる口 (`IPageCache`)・サイドバーの項目の右端の知らせの丸を、機能から出し入れする口 `INavigationService.SetBadge` (選ばれている項目と外している項目には出ない)・サイドバーの本体 `NavigationHost`・`NavigationHostViewModel`・`PageProvider`、ページを別のウィンドウに外す `PageDetacher`・`DetachedPageWindow`、移動の履歴と、タイトルバーに置く「戻る」「進む」のボタン `NavigationHistoryButtons`。アプリが `AddNavigationHost()` で登録し、`NavigationHost` をウィンドウに載せて使う。`AddFeatureService()` を先に登録しておく |
| `MmmSdk.WinUI.Components.Tray` | タスクトレイ (`TrayIcon`・`TrayIconOptions`・`ITrayMenuSource`・`TrayMenuItem`)・機能のトレイメニューの項目の登録は `AddTrayMenuSource`。DI 登録は `AddMmmSdkTray`(`SdkWinUIServiceCollectionExtensions` の中) |
| `MmmSdk.WinUI.Components.Terminal` | ターミナル (`ITerminalSession` / `PseudoConsoleSession`・`TerminalControl` で、xterm.js で描く)と、出力に特定の文字列が出たことを見つける `TerminalOutputWatcher` と、ConPTY にプロセスをつないで起動する部分 (`PseudoConsole`) |
| `MmmSdk.WinUI.Components.WebViews` | WebView2 の初期化 (`WebView2Setup.EnsureAsync`)で、保存先を指定して初期化する。同じプロセスの WebView2 は、同じ保存先なら同じ設定が要るので、ターミナルなど WebView2 を使う部品が共有する |
| `MmmSdk.WinUI.Components.Attachments` | 添付の画像を JPEG に変換する (`IImageConverter` / `ImageConverter`)・サムネイル (`ThumbnailImage.FromFile` で、`x:Bind` から呼ぶ) |
| `MmmSdk.WinUI.Components.DaysOfWeek` | 月〜日の 7 つのトグルボタンの曜日の選択欄 `WeekdayPicker` で、土は青、日は赤の文字と、土日の文字の色 `WeekdayColors` と、`CalendarDatePicker` のカレンダーで、土曜に青、日曜と祝日に赤の線を日の下に付ける添付プロパティ `CalendarHolidayColoring` |
| `MmmSdk.WinUI.Components.Errors` | 画面に出すエラー 1 件の状態 (`ErrorState` で、`InfoBar` に結び付ける)・復旧できないエラーの最後の受け皿 (`FatalErrorHandler`) |
| `MmmSdk.WinUI.Components.Hosting` | WinUI のアプリの起動と終了の骨格 `AppHost`。多重起動の確認・エラーログと `FatalErrorHandler` の用意・Host の組み立て・起動の失敗の報告・終了の順序を持つ |
| `MmmSdk.WinUI.Controls` | `TimeInputBox`(時刻の入力欄で、空にもできる)・`LinkArea`(押せる領域)・`RefreshButton`(ページの見出しの行の右端に置く、アイコンだけの更新ボタン)・`OverflowRowLayout`(`ItemsRepeater` の要素を 1 行に並べ、収まらない分を隠すレイアウト)・`TreeGridView`(木構造の列と、入力列を持つ表で、固定の列・上に固定する行・仮想化に対応) |
| `MmmSdk.WinUI.Utilities` | Window の拡張メソッド (前面に出す `SetForeground`・トレイや最小化から戻して前面に出す `BringToFront` (別の仮想デスクトップにあるときは、見ているデスクトップへ移してから出す)・DPI 倍率 `GetDpiScale`・タイトルバー `UseCustomTitleBar`・`UseFixedPresenter`・`ResizeClientDip`・`MoveCentered` など、クラスは `WindowExtensions`)・作業領域に収める計算 (`WindowPlacement`)・標準のメッセージボックス (`NativeMessageBox`)・IME のオン/オフ (`ImeControl`)・`TreeView` の選択を ViewModel と合わせる補助 (`TreeViewExtensions`)・ビジュアルツリーの検索 (`VisualTreeSearch`)・入力した直後に、要素の下へ短く出して消える警告の吹き出し (`WarningBubble`)・複数行の `TextBox` で、キャレットが表示の外に出たらスクロールする (`TextBoxExtensions.KeepCaretVisible`) |
| `MmmSdk.WinUI` | DI への登録 (`AddMmmSdkWinUI` / `AddMmmSdkTray`) |

#### MmmSdk.Db.Sqlite

| 名前空間 | 内容 |
| --- | --- |
| `MmmSdk.Db.Sqlite.Components.Connections` | SQLite のデータベースファイルを開いて処理を実行する入口の `SqliteDatabase`・設定の `SqliteDatabaseOptions`・版を上げるスクリプトの `SqliteMigration`。壊れたファイルは退避して作り直す。詳しくは [docs/db-sqlite.md](docs/db-sqlite.md) |

#### MmmSdk.Db.SqlServer

| 名前空間 | 内容 |
| --- | --- |
| `MmmSdk.Db.SqlServer.Components.Connections` | SQL Server への接続は `SqlServerConnectionFactory`、接続の設定は `SqlServerConnectionOptions` / `SqlServerAuthentication`、接続の失敗は `SqlServerConnectionException`。詳しくは [docs/db-sqlserver.md](docs/db-sqlserver.md) |

## 技術スタック

- .NET 10
- WinUI 3 (Windows App SDK 2.5)… `MmmSdk.WinUI` のみ
- CommunityToolkit.Mvvm … `MmmSdk.WinUI` のみ
- Microsoft.Data.SqlClient … `MmmSdk.Db.SqlServer` のみ
- Microsoft.Data.Sqlite … `MmmSdk.Db.Sqlite` のみ
- WebView2 + [xterm.js](https://xtermjs.org/) 6.0.0 / addon-fit 0.11.0 / addon-serialize 0.14.0 を、ターミナル描画と、ページを別のウィンドウへ移すときの画面の引き継ぎに使う。いずれも MIT で、`MmmSdk.WinUI/Components/Terminal/Assets/` に同梱し、ライセンスファイルも同じ場所に置く
- Microsoft.Extensions.DependencyInjection.Abstractions (DI 登録用の拡張メソッド)
- Microsoft.Extensions.Hosting … `MmmSdk.WinUI` のみ (`AppHost` が Host を組み立てる)
- System.Text.Json (ソース生成)で、トリミング・AOT でも動く形にする。`MmmSdk.Core` は `IsTrimmable` / `IsAotCompatible` を有効にして、ビルドが検査する

## 必要環境

- Windows 10 (1809) 以上 … `MmmSdk.WinUI` を使う場合
- x64 … 既定は x64 専用でビルドします。`MmmSdk.Core` だけは AnyCPU です。ブラウザで動くアプリの画面側が、アプリの `.Core` 経由で参照するためです。ほかのプロジェクトは x64 で、参照するアプリも x64 にします
- .NET 10 SDK
- Visual Studio 2026 以降 (「WinUI アプリケーション開発」ワークロード)

## アプリへの組み込み方

### 1. サブモジュールとして追加

アプリのリポジトリに、Git サブモジュールとして取り込みます。

```powershell
git submodule add https://github.com/Mimumumimu/MmmSdk.git external/MmmSdk
```

アプリを clone する人は `git clone --recurse-submodules` で取得します。取りこぼしたときは `git submodule update --init --recursive` を実行します。

### 2. プロジェクト参照

アプリの csproj から参照します。UI に依存しない層からは `MmmSdk.Core` だけを参照します。

```xml
<ItemGroup>
  <ProjectReference Include="..\external\MmmSdk\MmmSdk.WinUI\MmmSdk.WinUI.csproj" />
</ItemGroup>
```

### 3. DI への登録

Generic Host などの `IServiceCollection` に登録します。`AddMmmSdkCore` を先に呼んでください。通知ダイアログが位置の保存とリンクを開く処理を使うためです。

```csharp
services.AddMmmSdkCore(Path.Combine(AppContext.BaseDirectory, "Data")); // JSON の保存先フォルダー
services.AddMmmSdkWinUI();
```

| メソッド | 登録するもの |
| --- | --- |
| `AddMmmSdkCore(dataDirectory)` | `IJsonFileStore`・`ISettingsStore`・`IWindowPositionService`・`IPathOpener`・`ISecretStore` を登録する。すべて Singleton で、実装の型ではなくインターフェースで受け取るので、ViewModel のテストでモックに差し替えられる |
| `AddFeatureService()` | `FeatureService`・`IFeatureStatus` を登録する。Singleton で、機能のオン・オフの管理を行う。ホストが 1 回だけ呼び、`ISettingsStore` を先に登録しておく |
| `AddMmmSdkTray(options)` | `TrayIconOptions`・`TrayIcon`。`TrayIcon` は Singleton。トレイを使うアプリだけが呼ぶ。`TrayIcon` は `FatalErrorHandler` を受け取るので、アプリが先に `AddSingleton(fatalErrors)` で登録しておく。`AppHost` を使うアプリは、`AppHost.Build` が登録する |
| `AddMmmSdkWinUI()` | `INotificationDialogService`・`Func<NotificationWindow>`(通知ウィンドウを作る処理)・`DialogService`(`IDialogService` と `IDialogHost` が同じインスタンスを返す)・`IFilePickerService`・`IFolderPickerService`・`IImageConverter`・`IClipboardService`・`ISpeechService` は、すべて Singleton で、`NotificationWindow`・`NotificationWindowViewModel` は Transient |

## 使い方

### JSON ファイルの読み書き (`JsonFileStore`)

アプリ固有のデータも、DI から受け取った `IJsonFileStore` で同じフォルダーに保存できます。型の情報は、アプリ側で `JsonSerializable` 登録した `JsonTypeInfo<T>` を渡します。ソース生成を使います。

SDK と同じ書式 (インデントあり・日本語や記号をエスケープしない・コメントと末尾のカンマを許す・プロパティ名の大文字小文字を区別しない)にするには、Context を `ReadableJsonOptions.Create()` で作ります。設定は Context に結び付くので、Context ごとに `Create()` で新しく作ってください。

```csharp
[JsonSerializable(typeof(LinkMenu))]
internal sealed partial class MyJsonContext : JsonSerializerContext
{
    public static MyJsonContext Readable { get; } = new(ReadableJsonOptions.Create());
}
```

```csharp
var result = await store.ReadAsync("Links.json", MyJsonContext.Readable.LinkMenu);
var menu = result.Value ?? new LinkMenu();   // ファイルが無い・空・壊れていたときは null
if (result.RecoveryMessage is { } message)
{
    // 壊れていたファイルを退避した。画面で知らせる
}

await store.WriteAsync("Links.json", menu, MyJsonContext.Readable.LinkMenu);
```

- 読み込みの結果は `DataLoadResult<T>`(`Value` と `RecoveryMessage`)です
- JSON として読めないファイルは `名前.broken-yyyyMMdd-HHmmss.json`(同じ秒に重なったら `-2` 以降)へ名前を変えて退避し、`Value` は null、`RecoveryMessage` にユーザー向けのメッセージが入ります。退避したファイルは自動では消しません
- 0 バイト・空白だけのファイルは、退避せずに null として扱います
- ロック・権限などで読み書きできないときは `DataFileException`(メッセージはそのまま画面に出せる形)
- 読み込み・書き込みはファイル操作ごとに、ファイル名ごとのロックを取るので、別スレッドから同時に呼べます (別のファイルは待たせません)

### 汎用設定ストア (`ISettingsStore`)

アプリ共通の小さな設定を `Data/AppSettings.json` の 1 ファイルにまとめて保存します。キーには機能ごとの接頭辞を付けて衝突を避けます。

```csharp
var minutes = settings.Get("Reminder.SnoozeIntervalMinutes", 15);         // 無い・型が合わないときは既定値
await settings.SetAsync("Reminder.SnoozeIntervalMinutes", 30);            // 保存し終えるまで待つ

// string / bool / int / long / double は型ごとの専用メソッド (`SettingsStoreExtensions` の拡張メソッド。それ以外の型は、ビルドで誤りになる)。それ以外の型は JsonTypeInfo を渡す
var options = settings.Get("Foo.Options", new FooOptions(), MyJsonContext.Default.FooOptions);
```

- `Get` は同期です。最初のアクセスで 1 度だけファイルを読み、以後はメモリから返します。起動時の準備で `EnsureLoadedAsync` を呼んでおくと、最初の読み込みを非同期で済ませられます (UI スレッドを止めません)
- ファイルが無い・空・壊れているときは空の設定として扱い、例外は出しません。壊れていたときは退避して `RecoveryMessage` に、読めなかったときは `LoadError` に理由が残ります
- 例外を出さずに「ある・型が合う」を確かめたいときは `TryGet(key, out value)` を使います。`int.TryParse` と同じ形です。`Get` は既定値を返す版です
- 読めなかった (`LoadError`)ときは `IsReadOnly` が true になります。一時的なロックだったときのために、保存のたびに 1 度だけ読み直し、読めれば、そのまま保存します。元のデータを上書きで消さないよう、`SetAsync` / `RemoveAsync` は何も保存せず `false` を返します。保存できたときだけ `true` です (例外にはしません)
- ほかに `Contains(key)` / `RemoveAsync(key)` があります

### ウィンドウ位置の保存 (`IWindowPositionService`)

```csharp
var position = positions.Load("Notification");                    // 保存が無ければ null
await positions.SaveAsync("Notification", new WindowPosition(x, y));

// 全モニターの作業領域に対して、ウィンドウが面積の 50% 以上見えているか
var visible = ScreenGeometry.IsVisibleEnough(windowRect, workAreas, 0.5);
```

位置は設定ストアに `WindowPosition.<キー>` として保存されます。

位置と大きさ (`WindowBounds`)は `LoadBounds(key)` / `SaveBoundsAsync(key, bounds)` で、`WindowBounds.<キー>` として保存されます。WinUI のウィンドウには、これを使って復元・保存を自動で行う `WindowBoundsKeeper`(`MmmSdk.WinUI.Components.Windowing`)があります。

```csharp
// コンストラクターで 1 回呼ぶだけ (ウィンドウが閉じたら自分で後始末する)
WindowBoundsKeeper.Attach(this, positions, "MainWindow", defaultWidthDip: 1280, defaultHeightDip: 720);
```

大きさは 100% を基準にした論理サイズ (DIP)で覚えるので、倍率の違うモニターへ移しても、同じ見た目の大きさを保ちます。最小の大きさは、`UseFixedPresenter` の `minimumSizeDip` に DIP で渡します。倍率が変わるたびに指定し直されます。保存が無い・画面外のときは既定の大きさ (DIP を DPI に合わせる)で出します。位置は、既定では Windows に任せます。`defaultPlacement: DefaultWindowPlacement.PrimaryBottomRight` を渡すと、主モニターの作業領域の右下 (端から 16 DIP)に出します。変更は 1 秒まとめて保存し、最小化・最大化・非表示の間は保存しません。

### パスを開く (`IPathOpener` / `PathTarget`)

```csharp
try
{
    await opener.OpenAsync(@"%USERPROFILE%\Documents");   // URL・ファイル・フォルダー・実行ファイル
}
catch (PathOpenException ex)
{
    // ex.Message をそのまま表示できる
}

var kind = PathTarget.Classify(path);   // Empty / Url / Folder / Executable / File / NotFound
```

- 環境変数を展開し、前後の空白・引用符を取り除いてから開きます
- シェル実行はバックグラウンドで行います。実行ファイルは、そのファイルのフォルダーを作業フォルダーにして起動します
- `Classify` はファイルの有無を調べるので、ネットワーク上のパスでは時間がかかることがあります (UI スレッドから呼ばない)

### 通知ダイアログ (`INotificationDialogService`)

UI スレッドから呼びます。ウィンドウはアプリ内で常に 1 枚で、中は、通知の送り元 (機能)ごとの「節」を並べます。送り元が通知すると、その送り元の節だけが入れ替わり、ほかの送り元の節は残ります。  
節の `OnClosed` は、節が窓から無くなったときに呼ばれます。  
クリックと、×・Alt+F4 で呼ばれ、同じ送り元の次の通知による入れ替えでは呼ばれません。  
前の通知の内容を持ち越して次の節に足す送り元が、×で閉じたときに持ち越しを捨てるために使います。

```csharp
// 機能の通知は、送り元のキーと並びの値を決めた節で出す。値の小さい順に、上から並ぶ
notifications.Show(new NotificationSection("Reminders", 4, "リマインダー",
[
    new NotificationItem("定例ミーティング", "https://example.com/meeting"),
    new NotificationItem("日報を書く"),
],
OnClicked: () => { /* この節をクリックして閉じたときだけ呼ばれる */ }));

// エラーの知らせなど、機能の通知ではないものは、汎用の節として出す
notifications.Show("お知らせ", "メッセージだけの簡易通知");
```

- フォーカスを奪わず、常に最前面に表示します (Alt+Tab には出ません)
- ドラッグで移動します。節をクリックすると、その節だけが閉じ、ほかの節は残ります。全部の節が無くなったら、ウィンドウが閉じます。本文のリンクをクリックすると `PathOpener` で開きます
- 表示位置は `"Notification"` に保存・復元します。保存位置が画面外になっていたら、プライマリモニターの作業領域の右下に出します
- 表示されたときに、ウィンドウ全体を数回点滅させて知らせます

### 読み上げ (`ISpeechService`)

UI スレッドから呼びます。Windows 標準の音声合成で、日本語の音声で読み上げます。

```csharp
await speech.SpeakAsync("会議の時間です。");   // 合成と再生の開始まで待つ (読み上げの終わりは待たない)
speech.SpeakAsync("会議の時間です。").Forget();  // 待たずに走らせるとき
```

- 読み上げ中に呼ぶと、前の読み上げを止めて新しいほうを読みます (重なりません)
- 日本語の音声が入っていない PC では、何も読まずに戻ります
- 音量は `await speech.SetVolumePercentAsync(50);`(0〜100)で保存します。既定は 50 です。設定ストア (`ISettingsStore`)の `Speech.VolumePercent` に入り、読み上げのたびに使われます。アプリの再生音量で、Windows の音量とは別です。読み込めなかった設定ファイルには保存せず `false` を返します。判定は `IsVolumeReadOnly` です。現在の値は `VolumePercent`
- システムのメディア操作 (音量キーの表示・再生キー)には出ません

### 音声機器を眠らせない無音の出力 (`IAudioKeepAlive`)

光デジタル出力など、無音が続くと信号を止める機器で、読み上げの頭が切れるのを防ぎます。

```csharp
await keepAlive.StartAsync();   // 無音を流し始める (出力機器が無いときは false。機器が現れたら自動で始まる)
await keepAlive.StopAsync();    // 止める
```

- 出力ノードだけの `AudioGraph` で、アプリのコールバックは無く、CPU をほぼ使いません
- 流している間は、既定の出力機器が変わったら、流し直します
- 流れるのはデジタルのゼロです。ゼロだけで止まる機器では効かないことがあります ([docs/audio.md](docs/audio.md))

### 確認ダイアログ・ファイル/フォルダー選択・擬似モーダル (`MmmSdk.WinUI.Components.Dialogs`)

UI スレッドから呼びます。ダイアログの親は `IDialogHost`(実装は `DialogService`)が決めます。アプリは具象型ではなく、確認ダイアログは `IDialogService`、親の決定は `IDialogHost` に依存します。親の決め方は、いちばん手前のモーダルウィンドウ → 最後に操作したウィンドウ → 最初に登録したウィンドウの順です。

```csharp
// 起動時に、親の候補にするウィンドウを登録する (最初に登録したウィンドウが、最後の手段の親になる)
dialogs.TrackWindow(mainWindow);

if (await dialogs.ConfirmAsync("削除", "削除しますか？", "削除", "キャンセル")) { /* 「削除」が押された */ }  // 既定のボタンなし (Enter で実行しない)

var file = await filePicker.PickFileAsync();       // キャンセルなら null
var folder = await folderPicker.PickFolderAsync(); // キャンセルなら null
var files = await filePicker.PickFilesAsync();     // 複数選択。キャンセルなら空
var path = await filePicker.PickSaveFileAsync("report.txt"); // 保存先 (名前を付けて保存)。キャンセルなら null

// 保存先に同じ名前のファイルがあるとき (Windows のコピーの確認と同じ形。最後の引数を省くと「ファイルごとに決める」を出さない)
var choice = await dialogs.AskFileConflictAsync("置換またはスキップ", "同じ名前のファイルが 3 個あります。", "置き換える", "スキップする", "キャンセル", "ファイルごとに決める");
// choice は FileConflictChoice.Replace / Skip / DecideEach / Cancel

// クリップボードのテキスト (UI 型に触れずに使える)
clipboard.SetText("テキスト");
var text = await clipboard.GetTextAsync();         // テキストが無ければ null

// 秘密 (API キーなど)。Windows の資格情報マネージャーに、名前ごとに 1 件保存する (設定ファイルには書かない)
secrets.Set("MyApp.ServiceKey", apiKey);           // 同じ名前があれば上書き。書けなければ SecretStoreException
var key = secrets.Get("MyApp.ServiceKey");         // 無ければ null
secrets.Remove("MyApp.ServiceKey");                // 消したら true。もともと無ければ false
```

アプリ固有のウィンドウを擬似モーダルで開くときは、ウィンドウに `PseudoModal` を付け、`IDialogHost.ShowModalAsync` で開きます。親は `Owner` です。アプリ固有の `ContentDialog` は、開く前に `IDialogHost.Attach(dialog)` を呼びます。親の画面と、ライト・ダークのテーマを渡します。`XamlRoot` を直接代入すると、ダークモードで背景と中身のテーマが食い違います。

```csharp
var modal = new PseudoModal(window);                       // ウィンドウのコンストラクターで作る
await dialogs.ShowModalAsync(window, owner =>
{
    modal.SetOwner(owner);                                 // 表示の前に親を設定
    modal.Show();                                          // 親を操作できなくして表示
    // …閉じるまで待つ。コードから閉じるときは modal.Close()…
    return Task.FromResult(true);
});
```

ウィンドウの前面表示・DPI 倍率・タイトルバー・大きさ・位置合わせは、`Window` の拡張メソッド (`MmmSdk.WinUI.Utilities`)です。

```csharp
window.Activate();
window.SetForeground();            // 前面に出す
var scale = window.GetDpiScale();  // 100% で 1.0。表示の前でも取れる

window.UseCustomTitleBar(titleBarArea, iconPath);                        // アイコン + タイトルバーを自分で描く
window.UseFixedPresenter(isDialog: true, isResizable: false);            // 最大化・最小化できないウィンドウ
window.UseFixedPresenter(isDialog: true, isResizable: true, isMaximizable: true);  // 最大化はできて、最小化はできないウィンドウ
window.ResizeClientDip(360, 440, scale);                                 // 論理サイズ (DIP)と倍率で大きさを決める
window.MoveCentered(new RectInt32(x, y, width, height));                 // 範囲の中央に置く (作業領域に収める)
```

### 標準のメッセージボックス (`NativeMessageBox`)

WinUI のウィンドウやアプリの初期化より前でも出せます。多重起動の案内など、画面を作る前に知らせたいときに使います。閉じられるまで待ちます。

```csharp
NativeMessageBox.ShowInformation("MyApp はすでに起動しています。", "MyApp");
NativeMessageBox.ShowError("起動できませんでした。", "MyApp");
```

### エラーのログと、復旧できないエラーの処理 (`ErrorLog` / `FatalErrorHandler`)

エラーの扱いは 3 段階です。

1. **予測できる失敗**(ファイル・JSON・OS・COM など)は、範囲を絞った `catch` で受けて、画面に出す。例は `ErrorState` の InfoBar。使い続けられる
2. **復旧が難しい失敗・予想外の失敗 (バグ)**は、`FatalErrorHandler.Report` で、ログ → 後始末 (トレイのアイコンを外すなど)→ ダイアログ → 終了
3. **`try/catch` を書けない場所**(`async void`・タイマー・待たれないタスク)は、`AttachTo` が付ける安全網が、2 と同じ処理を行う

```csharp
// アプリの最初 (Host を作る前)に作って付ける。DI にも登録して、トレイなどの SDK の部品に渡す
// WinUI のアプリは、下の「アプリの起動と終了」の AppHost が、この作成・AttachTo・DI への登録を行う
var fatalErrors = new FatalErrorHandler(new ErrorLog(Path.Combine(AppContext.BaseDirectory, "Logs")), "MyApp");
fatalErrors.AttachTo(this);                       // this は Application
services.AddSingleton(fatalErrors);

// 復旧できない失敗を自分で見つけたとき
catch (Exception ex)
{
    fatalErrors.Report("起動に失敗しました", ex);   // 戻らない
}
```

- `ErrorLog`(`MmmSdk.Core.Components.Logging`)は `yyyy-MM-dd.log` に、時刻・場所・バージョン・OS・例外 (内部例外とスタックトレース)を追記します。落ちる直前に呼ばれるので、同期で書いて閉じてから戻ります。書けなかったとき (権限・ディスク)は、例外にせず `null` を返します
- ダイアログは WinUI ではなく標準のメッセージボックス (`NativeMessageBox`)なので、XAML が壊れていても出ます
- `AttachTo` は、UI スレッドの未処理例外 (`Application.UnhandledException`)・どのスレッドの未処理例外 (`AppDomain`)・待たれないタスクの例外 (`TaskScheduler.UnobservedTaskException`)を集めます。取り消し (`OperationCanceledException`)だけのタスクは報告しません
- 待たずに走らせるタスクは、`_ = SomeAsync();` で捨てずに `SomeAsync().Forget()`(`MmmSdk.Core.Utilities`)にします。捨てると、失敗が誰にも見えず、ガベージコレクションのときに初めて分かります。`Forget` は、失敗した時点で未処理例外にして、上の安全網が受けます。起きると分かっている失敗は、タスクの中で受けて画面に出してください
- `BeforeExit` イベントで、終了の直前の後始末ができます。`TrayIcon` はこれでトレイのアイコンを外します。呼ばれるスレッドは決まっていません
- 複数のスレッドから同時に報告されたときは、最初の 1 つだけが報告し、ほかは終了を待ちます
- `ErrorLog` で書けないこと (スタックオーバーフロー・ネイティブ側の破損)は、.NET のハンドラー自体が動かないため、残せません
- ログは自動では消えません。例外のスタックトレースには、ユーザー名を含むパス (ソースのパスなど)が入ることがあります。ログを他の人に渡す・アプリを公開するときは、アプリの README に、この 2 点 (消えないこと・個人のパスが入りうること)を書いてください

### 画面に出すエラー (`ErrorState`)

ViewModel が `ErrorState` を 1 つ持ち、`InfoBar` に結び付けます。閉じるボタンは TwoWay の結び付けで `IsOpen` を false にするので、閉じる処理は書かなくてよい。

```csharp
public ErrorState Error { get; } = new();

Error.Show("保存できませんでした");     // 表示する
Error.Set(loadError ?? recoveryMessage); // あれば表示、null なら消す
Error.Clear();                           // 消す
```

```xml
<InfoBar IsOpen="{x:Bind ViewModel.Error.IsOpen, Mode=TwoWay}"
         Message="{x:Bind ViewModel.Error.Message, Mode=OneWay}" Severity="Error" />
```

### 多重起動の防止 (`SingleInstanceGuard`)

アプリを区別する名前を渡します。EXE のパスごとに判定するので、別のフォルダーの EXE (Debug / Release など)は同時に起動できます。

```csharp
var guard = new SingleInstanceGuard("MyApp");   // アプリ起動の最初に作って、フィールドで持ち続ける
if (!guard.IsFirstInstance) { /* すでに起動している。メッセージを出して終了する */ }
```

WinUI のアプリは、`AppHost` がこの確認を行います。

### アプリの起動と終了 (`AppHost`)

WinUI のアプリの `App` に、起動と終了の骨格を書き写さずに済みます。`App` に書くのは、DI の登録と、起動の途中でする画面の準備だけです。

```csharp
public App()
{
    _appHost = new AppHost(this, "MyApp", logDirectory);   // 多重起動の確認・エラーログ・未処理の例外の受け皿
    InitializeComponent();
    _appHost.Build(ConfigureServices);                     // Host を組み立てる。ConfigureServices の中で AddMmmSdkWinUI() を呼ぶ
}

protected override async void OnLaunched(LaunchActivatedEventArgs args)
{
    await _appHost.LaunchAsync(StartAsync);                // 失敗したら、ログ → ダイアログ → 終了
}

private async Task StartAsync()
{
    await _appHost.StartHostAsync();
    var services = _appHost.Services;
    // ここにアプリごとの起動の処理を書く
}

private Task ExitAsync() => _appHost.ExitAsync(_window);   // 準備 → ウィンドウを閉じる → Host の停止と破棄 → Application.Exit
```

- `Build` は、時刻・`ErrorLog`・`FatalErrorHandler` を DI に登録し、設定とログの既定は無効にします
- `ExitAsync` は二重に実行しません。終了の入口が複数あり、Host の停止を待つ間に、別の入口から続けて呼ばれうるためです
- `Application` を継承する基底クラスにしていません。`App.xaml` の根の要素を変えずに済ませるためです

### 定期処理の合図 (`ITicker`)

アプリ全体で 1 つのタイマーから、登録した処理へ、合図を渡します。機能は自分でタイマーを持たず、ここに登録します。`AddMmmSdkCore` で登録されます。

- タイマーは、登録のうち、いちばん早く来る時刻に掛け直す単発のタイマーです。毎秒起きる固定のタイマーではないので、登録が毎分だけなら、1 分に 1 回しか起きません。時刻は毎回、そのときの時計から求め直すので、時計の変更やスリープ明けに追従します。
- 合図は、時刻が来た登録にだけ渡し、戻りを待ちません。前の処理が続いている処理には、その回を渡さずに飛ばします。ほかの処理の合図は止めません。
- スリープ明けに、たまった分をまとめて動かしません。毎分の合図は、同じ分に同じ処理を 2 回動かしません。
- 処理が起こした予想外の例外は握りつぶさず、アプリの未処理例外の受け皿へ渡します。`Forget` と同じ扱いです。
- 返ってきた控え (`ITickSubscription`)は、持ち主 (画面・ViewModel)を閉じるときに `Dispose` します。解除しないと、メモリが漏れます。

合図の渡し方は、`TickTiming` で選ぶ 3 つです。

| 渡し方 | いつ渡すか | 向いている処理 |
|---|---|---|
| `OnTheMinute` | 毎分 00 秒に、全員へ同時に | リマインダーの判定・日付の変わりの監視 |
| `Staggered` | 毎分 1 回、登録ごとに決めた 1〜59 秒の秒に | DB を読み直す処理 (全員が同じ 1 秒に読みに来ないため) |
| `Interval` | 前に渡した時刻から、決めた間隔 (1 秒以上)がたつたびに | 1 分より短い周期の処理 |

```csharp
// 毎分 00 秒に動かす (リマインダーの判定など。登録した直後にも 1 回動かす)
var tick = ticker.Subscribe(async now => { /* 処理。now は現在の日時 */ },
    new TickOptions { RunImmediately = true, IsActive = () => features.IsEnabled(key) });

// DB を読み直す処理は、端末ごとにずらした秒に動かす。UI スレッドで状態を持つなら OnCallerContext にする
var poll = ticker.Subscribe(_ => ReloadAsync(),
    new TickOptions { Timing = TickTiming.Staggered, MinimumGap = TimeSpan.FromSeconds(30), OnCallerContext = true });
poll.MarkRan();   // 手動で取り込んだ直後は、MinimumGap の間、自動の取り込みを飛ばす
poll.Dispose();   // 解除する

// 10 秒おきに動かし、画面を見ているときだけ 2 秒おきにする
var sync = ticker.Subscribe(_ => SyncAsync(),
    new TickOptions { Timing = TickTiming.Interval, Interval = TimeSpan.FromSeconds(10) });
sync.SetInterval(TimeSpan.FromSeconds(2));   // 間隔を変える。直前の合図から数え直し、過ぎていればすぐ渡す
sync.WakeNow();                              // 次の時刻を待たず、すぐ動かす。前の処理が続いていれば飛ばす
```

`IsActive` は合図のたびに確かめ、false なら今回を飛ばします。機能のオン・オフや、管理者による無効は、起動後にも変わるためです。

#### 失敗が続いたときに間隔を延ばす

DB など外の相手を読む処理は、結果を返す登録にします。相手に届かなかったときだけ `TickResult.Failed` を返すと、`Ticker` が次の合図までの時間を延ばします。

```csharp
var poll = ticker.Subscribe(
    async _ => await TryReloadAsync() ? TickResult.Done : TickResult.Failed,
    new TickOptions { Timing = TickTiming.Staggered });
```

- 失敗のたびに、次の合図までの時間を 2 倍にします。延ばす前の時間は、`Interval` なら今の間隔、毎分の合図なら 1 分です。上限は `Ticker.MaxBackoff` (5 分)です。
- 全員の端末が同じ時刻に戻らないよう、延ばした時間の半分から全部のうちのどこかにばらつかせます。
- `Done` を返すと元に戻ります。ログインの前や読むものが無いときは、相手に届かなかったのではないので `Done` を返します。
- 飛ばした回は、延ばす状態を変えません。`WakeNow` は、延ばしている間もすぐ動かします。
- 例外は、これまでどおり未処理例外の受け皿へ渡します。`Failed` にするのは、起こると分かっている失敗だけです。

### 分単位の時刻の計算 (`MinuteTime`)

秒以下を切り捨てます。

```csharp
var minute = MinuteTime.TruncateToMinute(now);   // 秒以下を切り捨てる
```

### 日付が変わったことの検知 (`DayChangeWatcher`)

画面に出している日付と今の日付を、`ITicker` の合図で毎分比べ、違っていたら知らせます。「次の 0 時まであと何時間」と予約する方式と違い、スタンバイや時計の変更でずれても、最大 1 分で追いつきます。

```csharp
var watcher = new DayChangeWatcher(ticker);
watcher.MarkShown(now);                      // 画面を作ったら、使った日時を覚えさせる
watcher.Start(() => { /* 日付が違う。読み直す */ });   // スレッドプールで動く。違いが直るまで毎分呼ぶ
watcher.Dispose();                           // 止める
```

### ターミナル・シェル (`MmmSdk.WinUI.Components.Terminal` / `MmmSdk.Core.Components.Shells`)

シェルを動かして画面に出す部品です。起動するシェルは `ShellInfo(Path, Kind)` で表し、既定は `ShellLocator.Default`(PATH 上の `pwsh.exe`、無ければ Windows PowerShell)です。

```csharp
services.AddTransient<ITerminalSession, PseudoConsoleSession>();   // 利用側ごとに 1 つ。Host の破棄時にシェルも終了する
```

```xml
<!-- xmlns:terminal="using:MmmSdk.WinUI.Components.Terminal" -->
<terminal:TerminalControl Session="{x:Bind ViewModel.Terminal}" UserDataFolder="{x:Bind local:AppPaths.WebView2Directory}" />
```

```csharp
session.WorkingDirectory = directory;                       // Start の前に設定する
session.Shell = new ShellInfo(path, ShellKind.PowerShell);  // 既定以外のシェルを使うとき
session.Shell = ShellLocator.Wsl;                           // WSL (既定のディストリビューションの既定のシェル)を使うとき
if (ShellCommands.TryChangeDirectory(session.Shell, directory, out var command))
{
    session.Submit(command);                                // 貼り付けとして入力し、Enter で確定する (WSL では cd -- '/mnt/d/...')
}
if (ShellCommands.TryConvertPath(session.Shell, filePath, out var shellPath))
{
    // CLI に渡すパス (WSL では D:\a.txt → /mnt/d/a.txt、\\wsl.localhost\Ubuntu\tmp\a.jpg → /tmp/a.jpg)
}
```

- 起動するシェルを、読み込みなどが済んでから決めるときは、XAML で `Session` をつながず、決めてからコードで `TerminalView.Session = session` と渡してください。渡したときに起動します。起動したあとにシェルを替えるときは、`session.Shell` を替えてから `TerminalView.RestartSessionAsync()` を呼んでください

- 出力に特定の文字列が出たことを知りたいときは、`TerminalOutputWatcher` を使います。制御文字と空白を除き、大文字小文字を区別せずに探します。見つけると一度だけ `Matched` を通知し、利用者の入力 (`ITerminalSession.InputWritten`)があるまで探すのを止めます。通知はバックグラウンドのスレッドから来るので、画面を触るときは UI スレッドへ移してください
- xterm.js のファイルは、参照するアプリの出力フォルダー (`Assets/Terminal/`)へ自動でコピーされます
- `UserDataFolder` は WebView2 のデータ (キャッシュなど)の保存先です。省略すると、EXE の隣に `<EXE 名>.WebView2` フォルダーができます。読み込まれる前に設定してください (初期化のときに 1 回だけ読みます)
- 画面側の WebView2 ランタイムが無いときは、ターミナルの場所に理由が文字で出ます (ほかの機能は使えます)
- 既定のシェルの探索は、最初に読むときにディスクへ触れます。UI スレッドで初めて読まないよう、起動時の準備で `_ = ShellLocator.Default` をバックグラウンドから読んでください

### ConPTY (`MmmSdk.WinUI.Components.Terminal`)

`PseudoConsole.Start` で、擬似コンソールにつないだプロセス (シェルなど)を起動します。端末の描画やキー入力の解釈は持ちません。出力は端末のエスケープシーケンスを含んだ UTF-8 のバイト列のままです。

```csharp
using var console = PseudoConsole.Start("pwsh.exe", workingDirectory, columns: 120, rows: 30);

console.Input.Write(Encoding.UTF8.GetBytes("dir\r"));      // プロセスへの入力
var read = console.Output.Read(buffer);                    // プロセスからの出力 (別のタスクで読み続ける)
console.Resize(160, 40);                                   // 端末の大きさを変える
ThreadPool.RegisterWaitForSingleObject(console.ExitHandle, (_, _) => { /* プロセスが終了した */ }, null, Timeout.Infinite, true);
```

使い終わるときは、出力を読み続けたまま `Close()`(プロセスがまだ動いていれば終了する)→ 読み取りが終わるのを待つ → `Dispose()` の順です。起動に失敗したときは、作った分を片付けてから `Win32Exception`(または `COMException`)を投げます。

### タスクトレイ (`MmmSdk.WinUI.Components.Tray`)

トレイを使うアプリだけが登録します。`AddMmmSdkWinUI` には含まれません。`TrayIcon` は UI スレッドで解決します。

```csharp
services.AddMmmSdkTray(new TrayIconOptions(
    ToolTip: "MyApp",                  // ツールチップ。エラー通知のタイトルにも使う
    WindowClassName: "MyApp_Tray",     // 通知を受ける非表示ウィンドウのクラス名 (アプリごとに別の名前)
    ExitText: "終了",                  // メニュー末尾の終了項目 (アプリの言語で渡す)
    IconPath: Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico")));   // 省略すると標準のアイコン

// 機能ごとにメニューの項目を足す (直接登録した元は登録順に並ぶ。機能 (プラグイン)は `AddTrayMenuSource` で登録し、`AddFeaturePlugin` の order の順に並ぶ)
services.AddSingleton<ITrayMenuSource, MyTrayMenuSource>();
```

```csharp
public sealed class MyTrayMenuSource : ITrayMenuSource
{
    // メニューを開くたびに呼ばれる
    public IReadOnlyList<TrayMenuItem> GetItems() =>
    [
        TrayMenuItem.Command("開く", () => OpenAsync()),
        TrayMenuItem.Submenu("リンク", [TrayMenuItem.Command("例", () => OpenAsync()), TrayMenuItem.Separator]),
        TrayMenuItem.Disabled("説明 (押せない)"),
    ];
}
```

```csharp
var tray = provider.GetRequiredService<TrayIcon>();
tray.OpenRequested += (_, _) => ShowMainWindow();    // アイコンの左クリック
tray.ExitRequested += (_, _) => ExitApp();           // メニューの終了
tray.Show();                                         // アイコンを出す
tray.ShowNotification("タイトル", "本文", isError: false);   // バルーン通知
```

- 項目の処理の予測できる失敗は、処理の中で受けて、その機能のやり方で知らせてください (受けなかった例外は、バグとして、上の安全網がログ → ダイアログ → 終了で受けます)
- 終了時は `TrayIcon` を `Dispose` する。DI の破棄で行われる。各機能の後始末のあとに消したいときは、機能より先に解決しておく (DI は作った順の逆に破棄する)

### コントロール・IME (`MmmSdk.WinUI.Controls` / `Utilities`)

```xml
<!-- xmlns:controls="using:MmmSdk.WinUI.Controls" -->
<controls:TimeInputBox Hour="{x:Bind ViewModel.Hour, Mode=TwoWay}" Minute="{x:Bind ViewModel.Minute, Mode=TwoWay}" />

<controls:LinkArea IsLinkEnabled="{x:Bind HasLink}" Tapped="OnLinkTapped">
    <TextBlock Text="件名" />
</controls:LinkArea>
```

```csharp
ImeControl.TurnOn();    // 日本語を打つ欄にフォーカスが来たとき
ImeControl.TurnOff();   // 英数字を打つ欄にフォーカスが来たとき
```

高さを固定した複数行の `TextBox` は、末尾で Enter を押したときなどに、キャレットは動くのに表示がスクロールされないことがあります。`textBox.KeepCaretVisible()` (`TextBoxExtensions`)を、画面を作るときに 1 回呼ぶと、キャレットが表示の外に出たときだけ、見える位置までスクロールします。縦方向だけで、折り返す入力欄向けです。

```csharp
InputBox.KeepCaretVisible();
```

### 添付ファイルの一時保存 (`AttachmentStore`)

アプリごとの名前を渡して登録します。`AddMmmSdkCore` には含まれません。

```csharp
services.AddSingleton(provider => new AttachmentStore("MyApp", provider.GetRequiredService<TimeProvider>()));

var path = await store.AddAsync(bytes, "image.jpg");      // データをファイルとして添付 (連番付き)
store.Remove(path);                                       // 取り除く (今のセッションの添付だけ。空ならフォルダごと削除)
store.CloseSession();                                     // 送信済み。次の添付は新しいセッションへ
```

保存するのは、元がファイルではないもの (貼り付けた画像など)だけです。ディスク上にあるファイルは、コピーせずに元のパスをそのまま使ってください 。ファイルをコピーする口はありません。

WSL で動く CLI に渡すときは、WSL の /tmp に保存する `AttachmentStore.ForWsl("MyApp", timeProvider)` を使い、保存先のパスを `ShellCommands.TryConvertPath` で `/tmp/MyApp/...` にして渡してください。WSL の /tmp は WSL の起動のたびに空になる (systemd が有効なとき)ので、終了時の削除はしません。

### ビジュアルツリーの検索 (`VisualTreeSearch`)

```csharp
var scrollViewer = VisualTreeSearch.FindDescendant<ScrollViewer>(treeView);              // 型で探す
var delete = VisualTreeSearch.FindDescendant<Button>(numberBox, "DeleteButton");         // 型と名前で探す
```

### TreeView の選択 (`TreeViewExtensions`)

`ItemsSource` でデータを渡した `TreeView` の選択は、`x:Bind` の双方向にできません。選択の変更とクリックされた行から、データを取り出せます。

```csharp
private void OnTreeSelectionChanged(TreeView sender, TreeViewSelectionChangedEventArgs args)
    => ViewModel.SelectedItem = args.GetAddedItem<MyItem>();      // 新しく選ばれたデータ

var item = tree.FindItem<MyItem>(e.OriginalSource);               // クリックされた要素の行のデータ
var row = tree.FindContainer(e.OriginalSource);                   // クリックされた要素の行 (TreeViewItem)
```

### 収まらない分を隠す行 (`OverflowRowLayout`)

```xml
<ItemsRepeater ItemsSource="{x:Bind Chips}">
    <ItemsRepeater.Layout>
        <controls:OverflowRowLayout x:Name="RowLayout" ReservedWidth="38" Spacing="6" />
    </ItemsRepeater.Layout>
</ItemsRepeater>
```

幅に収まらない要素は隠れます。`HiddenStartIndex` 以降が隠れた要素で、`HasHidden` が true のとき、右の `ReservedWidth` の幅に「⋯」ボタンを重ねて、隠れた要素の一覧を出します。`OverflowChanged` は配置の途中で起きるので、ボタンの表示は `DispatcherQueue.TryEnqueue` で配置のあとに変えてください。

## ドキュメント

| ファイル | 内容 |
| --- | --- |
| [docs/architecture.md](docs/architecture.md) | フォルダの層・プロジェクトの分け方・CsWin32・機能 (プラグイン)がホストへ入る口・部品の一覧 |
| [docs/storage.md](docs/storage.md) | JSON の読み書き・シリアライザの設定・壊れたファイルの扱い・汎用設定ストア・秘密の保存 |
| [docs/notification-dialog.md](docs/notification-dialog.md) | 通知ダイアログの見た目と挙動・ウィンドウ位置の保存・パスを開く処理 |
| [docs/dialogs.md](docs/dialogs.md) | 確認ダイアログ・ファイル/フォルダー選択・クリップボード・擬似モーダル・多重起動の防止 |
| [docs/speech.md](docs/speech.md) | 読み上げ (Windows 標準の音声合成)の仕組み |
| [docs/audio.md](docs/audio.md) | 音声機器を眠らせない無音の出力 (`AudioGraph`)の仕組み |
| [docs/tray.md](docs/tray.md) | タスクトレイのアイコン・メニューの仕組み |
| [docs/conpty.md](docs/conpty.md) | ConPTY (`PseudoConsole`)の仕組みと後始末の順序 |
| [docs/terminal.md](docs/terminal.md) | シェルの決定・ターミナルのセッションと画面 (xterm.js) |
| [docs/controls.md](docs/controls.md) | `TimeInputBox`・`LinkArea`・`TreeGridView`・`OverflowRowLayout`・`TreeViewExtensions`・IME・添付の一時保存・添付の画像 |
| [docs/db-sqlite.md](docs/db-sqlite.md) | SQLite のデータベースファイル (`MmmSdk.Db.Sqlite`)の使い方・開くときの決まり |
| [docs/db-sqlserver.md](docs/db-sqlserver.md) | SQL Server への接続 (`MmmSdk.Db.SqlServer`)の使い方・接続の決まり・失敗のメッセージ |

## バージョン

バージョンは `Directory.Build.props` の `Version` で決まります。ファイル・アセンブリのバージョンは自動で決まります。アプリとは別に上げます。

## ビルド

```powershell
dotnet build .\MmmSdk.slnx
```

ビルドの共通設定はリポジトリ直下にまとめています。アプリにサブモジュールとして取り込んだときも、SDK のプロジェクトはこちらの設定を使います。アプリ側の設定は混ざりません。

| ファイル | 内容 |
| --- | --- |
| `Directory.Build.props` | 全プロジェクト共通の設定 (Nullable・XML ドキュメントコメントの検査・コードスタイルのビルド時検査など) |
| `Directory.Packages.props` | NuGet パッケージのバージョンを持つ中央パッケージ管理で、csproj にはバージョンを書きません |
| `.editorconfig` | コードスタイル。未使用の using などはビルド時に警告になります |

アプリと共通のパッケージ (Windows App SDK など)のバージョンを上げるときは、SDK を先に上げてから、アプリ側を同じバージョンにします。

Win32 API の呼び出しは [CsWin32](https://github.com/microsoft/CsWin32) (`Microsoft.Windows.CsWin32`)が生成します。ビルド時だけ使い、配布物には入りません。使う API は `MmmSdk.WinUI/NativeMethods.txt` に書きます。

SDK 単体では実行できません。動作はアプリに組み込んで確認します。

## 更新の手順 (アプリ側から)

サブモジュールの中で作業するときは、先に `master` ブランチに切り替えます。detached HEAD のまま作業しません。SDK の変更を先にコミット・push し、そのあとアプリ側で「新しいコミットを指す」変更をコミットします。

```powershell
cd external/MmmSdk
git switch master
# …変更をコミットして push…
cd ../..
git add external/MmmSdk
git commit
```

## ライセンス

このプロジェクトは [MIT License](./LICENSE.txt) のもとで公開されています。

同梱しているサードパーティのライセンス:

- xterm.js (MIT License)… [`MmmSdk.WinUI/Components/Terminal/Assets/xterm.LICENSE.txt`](./MmmSdk.WinUI/Components/Terminal/Assets/xterm.LICENSE.txt)
- @xterm/addon-fit (MIT License)… [`MmmSdk.WinUI/Components/Terminal/Assets/addon-fit.LICENSE.txt`](./MmmSdk.WinUI/Components/Terminal/Assets/addon-fit.LICENSE.txt)
- @xterm/addon-serialize (MIT License)… [`MmmSdk.WinUI/Components/Terminal/Assets/addon-serialize.LICENSE.txt`](./MmmSdk.WinUI/Components/Terminal/Assets/addon-serialize.LICENSE.txt)
