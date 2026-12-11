# ターミナル (`MmmSdk.WinUI.Components.Terminal`)・シェル (`MmmSdk.Core.Components.Shells`)

シェルを動かして画面に出す部品。ConPTY ([conpty.md](conpty.md))の上に、セッションと、xterm.js で描く画面を載せる。

## 呼び方
- **ターミナル**: 画面のペインと、その実体 (ConPTY・xterm.js)だけを指す。`MmmSdk.WinUI.Components.Terminal`・`TerminalControl`・`ITerminalSession` はこの意味
- **シェル**: ターミナルの中で動かす、コマンドを打つ相手で、PowerShell・cmd・WSL がある。`ShellInfo`・`ShellKind`・`ShellLocator` はこの意味
- 同じ語を別の意味に使うと、値や名前が読み間違いやすいため、呼び分ける

## シェルの決定 (`MmmSdk.Core.Components.Shells`)
- `ShellInfo(Path, Kind)`: 起動するシェル 1 つ分。種類 (`ShellKind` = PowerShell / Cmd / Wsl)は、起動コマンドの文字列から推測せず、決める側が指定する。`CommandLine` は実行ファイルのフルパスを引用符で囲んだもの、`FileName` はフォルダーを除いた名前 (シェルの中で、そのシェル自身を呼ぶときに使う)
- `ShellLocator.Default`: 既定のシェル。PATH 上の `pwsh.exe` があればそれ、無ければ Windows PowerShell (システムフォルダー内)
  - PATH の項目のうち、相対パス (`.` など)は飛ばす。カレントフォルダーの同名のファイルが選ばれるのを防ぐため。前後の引用符は外す
  - 最初に読んだときに PATH を探し、ディスクへ触れて、結果を保持する。UI スレッドで初めて読まないよう、アプリは起動時の準備でバックグラウンドから読んでおく
  - BCL だけで書けるので Core に置く (Windows 専用なので `[SupportedOSPlatform("windows")]`)
- `ShellLocator.Wsl`: WSL のシェルで、システムフォルダーの `wsl.exe`。種類は `ShellKind.Wsl`。引数なしの wsl.exe は、既定のディストリビューションで、そのユーザーの既定のシェル (bash など)を起動する。開始位置は、セッションの `WorkingDirectory`(Windows のパス)を wsl.exe が Linux のパスに変換して使う。WSL が入っていない PC でも wsl.exe はあり、起動すると入れ方の案内を出して終了する
- `WslDistribution.TryGetDefaultName(out name)`: 既定のディストリビューションの名前で、`Ubuntu` など。WSL が登録するユーザーごとのレジストリ (`HKCU\Software\Microsoft\Windows\CurrentVersion\Lxss` の `DefaultDistribution` → その下の `DistributionName`)から読む (wsl.exe を起動しないので速い)
- `WslPath.TryToLinux(windowsPath, out linuxPath)`: Windows のパスを、WSL の中から見たパスにする (文字列の変換だけで、パスごとに wslpath を起動すると遅いため)
  - ドライブのパス `D:\work\a.txt` → `/mnt/d/work/a.txt`。WSL の共有 `\\wsl.localhost\Ubuntu\tmp\a.jpg`(旧来の `\\wsl$\...` も)→ `/tmp/a.jpg`
  - そのほかのネットワークのパス (`\\server\share\...`)は、WSL から同じ形では開けないので変換しない (`false`)
  - ドライブの割り当て先は WSL の既定の `/mnt/` とする。`/etc/wsl.conf` の `[automount] root` を変えた環境では違うパスになる。この値は WSL の中からしか読めない。WSL の共有のパスは、ディストリビューション名を見ずに変換する
- `ShellCommands.TryConvertPath(shell, windowsPath, out shellPath)`: Windows のパスを、そのシェルの中から見たパスにする。PowerShell・cmd はそのままで、WSL は `WslPath` で変換する。CLI へ渡すパス (添付など)に使う
- `ShellCommands.TryChangeDirectory(shell, directory, out command)`: 作業ディレクトリを移すコマンドを作る (`directory` は Windows のパス)
  - PowerShell は `Set-Location -LiteralPath '…'`(単一引用符なら `$` や `` ` `` が展開されない)。パス中の単一引用符は 2 つ重ねる。PowerShell は ASCII の `'` のほかに U+2018 / U+2019 / U+201A / U+201B も単一引用符として扱うので、この 4 文字も重ねる (フォルダー名に使える文字。重ねないと、文字列が途中で閉じて、残りがコマンドとして実行される)
  - cmd は `cd /d "…"`。cmd は対話入力で引用符の中でも `%名前%` を展開し、打ち消す方法もないので、`%` を含むパスは作らない (`false` を返す)
  - WSL は、パスを Linux の形にしてから `cd -- '…'` で、単一引用符なら何も展開されない。`--` で `-` から始まるパスもオプションと見なさない。中の `'` は `'\''` にする。WSL から開けないパスは作らない (`false`)

## セッション (`ITerminalSession` / `PseudoConsoleSession`)
- シェル 1 つ分。`Shell`(既定は `ShellLocator.Default`)と `WorkingDirectory` を、`Start` の前に設定する。`PseudoConsole` でシェルを起動し、出力の読み取り (`OutputReceived` で、バックグラウンドスレッドから通知)・終了の通知 (`Exited`)・入力 (`Write`)・サイズ変更 (`Resize`)を受け持つ
- `InputWritten`: キー入力と `Submit` で、利用者の入力がシェルへ送られたことを通知する。xterm.js が自動で返す報告は含めない。含めると、画面をクリックしただけで「入力があった」ことになるため。報告は、フォーカスの出入りの `ESC [ I` と `ESC [ O`、マウス、端末の問い合わせへの返事。矢印キーは、終端が A〜D・H・F・~ なので、報告と見分けられる
- `Submit(text)`: テキストを貼り付けとして入力し、続けて Enter で確定する。画面側 (`TerminalControl`)を通して xterm.js の `term.paste`(ブラケットペースト)で貼り付けるので、複数行でも CLI が 1 行ずつ実行せず、ひとまとまりで受け取る。画面が無いとき (未接続)は、そのまま書き込んで確定する
- `RestartAsync`: 古いシェルの終了待ち (最大で数秒)を UI スレッドの外で行ってから、同じ設定で起動し直す
- `Dispose` は同期のまま。アプリの終了時に呼ばれ、シェルを確実に終わらせる。`IAsyncDisposable` にしない理由は [conpty.md](conpty.md) にある。
- 出力の UTF-8 は、状態を持つデコーダーで復元する (読み取りの切れ目で多バイト文字が分かれても壊れない)

## 出力の監視 (`TerminalOutputWatcher`)
- セッションの出力に、指定した文字列が出たことを見つける。`SetPatterns` で文字列を差し替え、見つかると `Matched` を通知する (バックグラウンドスレッドから)
- 制御文字と空白を除き、大文字小文字を区別せずに探す。色やカーソル移動を文字の途中に挟む CLI でも、出力のかたまりの境目で文字列が分かれても、見つけるため。制御文字の読み飛ばしは、かたまりの境目をまたいで続ける。除く考え方は `terminal.js` の送信の合図の探し方と同じで、C# 側は DCS や `ESC ( B` のような形も読み飛ばす。除く規則を直すときは、両方を直す
- 見つけたら一度だけ通知し、`ITerminalSession.InputWritten` があるまで探すのを止める (CLI は同じ確認の枠を何度も描き直すので、止めないと、描き直しのたびに通知が来るため)
- 入力のあとは、出力が 150 ミリ秒途切れるまで探さない。ただし、入力から 500 ミリ秒で打ち切って探す (`SettleQuietMilliseconds`・`SettleMaxMilliseconds`)
  - 入力の直後に、CLI が画面全体を描き直し、前に出た文字も、もう一度出力に出るため。これを探すと、前の画面に残っている文字で通知が来る
  - 打ち切りがあるのは、考え中のスピナーなどで出力が途切れない CLI でも、そのあとに出る本物の確認を、探せるようにするため。送信の Enter のタイミングと同じ、最低と最長を持つ形
  - 画面全体の描き直しが、入力と関係なく起きたとき (ウィンドウの大きさを変えたときなど)は、防げない
- 文字列の意味 (何のために探すか)は、使う側が決める。CLI ごとの文言を SDK に書かない
- 使い終わったら `Dispose` で、セッションのイベントを外す

## 画面 (`TerminalControl`)
- WebView2 上の xterm.js で描く `UserControl`。`Session` に `ITerminalSession` を渡すと、入出力をつなぐ。`FocusTerminal()` でフォーカスを移す。表示したときと準備ができたときは、既定で自分でフォーカスを取る。入力欄が別にある画面は、`AutoFocus` を false にして取らせない。WebView2 にフォーカスがあると、ウィンドウ全体のショートカットが効かないため。画面から取り除いてもう使わないとき (タブを閉じる・ページを捨てる)は `Close()` を呼ぶ。セッションを外し、WebView2 のプロセスを解放する。呼ばないと、アプリを終了するまで残る。シェルは終了しないので、セッションの `Dispose` も呼ぶ。閉じたあとは再利用できない。
- シェルは、表示の準備 (xterm.js の `ready`)ができたときに、`Session` が渡されていれば起動する。準備のあとに `Session` を渡したときは、渡したときに起動する (起動するシェルを、読み込みなどが済んでから決めたいときは、決めてから `Session` を渡す)
- `RestartSessionAsync()`: シェルを起動し直す。起動していなければ起動する。セッションの `Shell` を替えたあとに呼ぶ。動いているシェル (とその中の CLI)は終了する。表示の準備がまだのとき・`Session` が無いとき・起動し直しの途中は何もしない。準備ができたときに、そのときの設定で起動する。起動し直しには端末の大きさが要るので、セッションではなく画面の口にしている
- IME の回避策: テキスト入力欄 (`TextBox`・`PasswordBox`・`RichEditBox`)から WebView2 へ直接フォーカスが移ると、タスクバーの IME は日本語入力のままなのに、キー入力が IME に渡らず英字が入る。JS 側では `keydown` の `keyCode` が 229 でなく通常のキーコードになり、`compositionstart` も出ない。別のウィンドウへ切り替えて戻るか、ほかの部品 (ツリーなど)を一度経由すると直る
  - 原因は特定できていない。WinUI または WebView2 側の不具合と考えている。IME のオン・オフの状態・XAML のフォーカスの状態・JS のフォーカスのイベントは、直るときと直らないときで同じ。ターミナルを先にクリックして IME をオンにしたときは起きない
  - 回避として、入力欄から WebView2 へ移るときだけ、見えない `FocusRelay` を挟んでから `FocusTerminal()` で端末に移す (`OnWebViewGettingFocus`)
  - 副作用は、入力欄 → ターミナルのときだけ、フォーカスの外れ・付け直しが 1 回ずつ増えること
  - 経由は 1 回だけにする。`FocusTerminal` の `_relayDone` が、その印になる。プログラムから `FocusTerminal()` を呼ぶと、`FocusRelay` へ向け直す呼び出しが「成功」と返るのに、フォーカスは入力欄のまま動かない。向け直しのたびに `FocusTerminal()` を呼び直す作りでは、止まらなくなって CPU を使い続ける。2 回目は、経由できていなくても、そのまま端末へ移す
  - WinUI・WebView2 の更新で直ったら、この処理と `FocusRelay` を外す。外して、入力欄 → ターミナルで日本語を打てれば確認できる。試して効果がなかったもの: IME の状態の引き継ぎ・`blur`/`focus` の付け直し・WebView への `Focus` の再呼び出し
- 変換候補の位置の補正 (`terminal.js`): Kiro などの TUI は、本物のカーソルを隠し、入力位置を反転表示の 1 マス (偽のカーソル)で描く。本物のカーソルは、最後に描いた行の末尾に置きっぱなしになる。入力位置へ動かす命令を出さない。xterm.js は IME の入力欄と変換中の文字を本物のカーソルの位置に置くので、変換候補が入力位置から離れた場所に出ていた
  - 補正は、本物のカーソルが `?25l` で隠れていて、画面に反転表示のマスが 1 つ (全角は 2 マス)だけのときに、本物のカーソルをそのマスへ移す。出力が途切れたとき (未処理の書き込みが無いとき)に移し、次の出力を書く前に元の位置へ戻す (アプリの相対移動を狂わせないため)
  - 効かないもの: カーソルを隠さないアプリ (bash など)・反転表示を偽のカーソルに使わない TUI
  - 出力の最後が行末の折り返し待ち (`x` が列数と同じ)だったときは、戻した位置が最後の桁になり、折り返し待ちは戻らない (描画の先頭で絶対位置を指定する TUI では問題にならない)
- フォント: `terminal.js` の `fontFamily` で、`Cascadia Mono` → `TermSymbols` → `Consolas` → `BIZ UDGothic` → `MS Gothic` の順に指定する。ブラウザは、前のフォントに字が無いときに、次のフォントで描く
  - `TermSymbols` は、記号用のフォント。`index.html` の `@font-face` で、PC に入っているフォントを `unicode-range` の範囲ごとに割り当てる。囲み文字 (①・ⓐ など、U+2460〜24FF)は `BIZ UDGothic` を 75% に縮めて、回る矢印 (↺ ↻)は `Segoe UI Emoji` で縮めずに、そのほかの矢印 (U+2190〜21FF)は `Segoe UI Symbol` で描く
    - 回る矢印に `Segoe UI Symbol` を使わない (字形が英小文字ほどの高さしかなく、小さく見えるため)
    - `Segoe UI Emoji` は回る矢印だけに使う (ほかの矢印には、絵文字の色つきの字形を持つものがあるため)
    - 囲み文字を縮めるのは、全角の字形が次の字に大きく重なり、丸数字が続くと読めなくなるため
    - 回る矢印は縮めない (縮めると、英小文字ほどの高さになり、小さく見えるため)
    - 決めた人: ユーザーが承認
    - 理由: Cascadia Mono に無い記号は、`Consolas` や `MS Gothic` の半角の字形で描かれ、周りの字より小さく細く出るため
  - 記号は 1 マスのまま、字形を右のマスへはみ出して描く。xterm.js は字を縮めず、字の間隔を詰めて、次の字の位置を合わせる。後ろに字が続くと、少し重なる
  - あいまいな幅の字を 2 マスと数える設定は入れない (Claude Code などのアプリは 1 マスと数えて画面を組み立てるので、枠線や行の折り返しが食い違って崩れるため)
    - 決めた人: Claude の判断
  - `BIZ UDGothic` を先頭にしない (罫線・矢印を全角の字形で持ち、1 マスからはみ出して、枠の縦線が半マスずれるため)
    - 決めた人: Claude の判断
  - 記号用のフォントは、起動したときに `document.fonts.load` で先に読み込む。xterm.js は、字を初めて描くときに幅を測って覚えるので、読み込みが間に合わないと、別のフォントの幅で覚えるため
- ブラウザとしての動きは止めてある。対象は再読み込み・右クリック・ズーム・新しいウィンドウ。ページの移動も、同梱の画面 (仮想ホスト)以外へは `NavigationStarting` で取り消す (`NewWindowRequested` の抑止と合わせて、外のページに切り替わらないようにする)
- xterm.js・addon-fit・addon-serialize は MIT のライセンスで、ライセンスファイルも同梱し、`MmmSdk.WinUI/Components/Terminal/Assets/` に置く。SDK の csproj が、参照するアプリの出力フォルダー (`Assets/Terminal/`)へコピーする。**アプリは何も書かなくてよい**。アセットはフォルダー内に平らに置く。サブフォルダーを足すときは、csproj のリンクの書き方を直す
- 仮想ホスト `terminal.mmmsdk.invalid` で `Assets/Terminal/` を読み込む。設定は `DenyCors`。守りは多重：ページの CSP (外部への通信・フレーム・フォームを禁止)・`AreHostObjectsAllowed = false`・ブラウザーの機能 (再読み込み・検索・印刷・ズーム・右クリックメニュー)を止める・メッセージの送信元の検査・Release で DevTools を無効化
- Ctrl+C のコピーは、クリップボードへ書き込めたときだけ選択を解除する。拒否されたときは選択を残し、`console.error` に出す。画面には出さない。サイズ変更の通知は 1 フレームに 1 回にまとめる
- ページの CSP は、xterm.js が `<style>` を足すため、style だけ inline を許可している
- C# ↔ JS は JSON メッセージで、C# → JS は `output` / `submit` / `focus` / `capture` / `restore`、JS → C# は `ready` / `input` / `resize` / `written` / `snapshot`。ページは `terminal.js`
- 出力は細切れに届くので、UI スレッドへ渡す前にまとめる。xterm.js の書き込み待ちがあふれて出力が捨てられないよう、描画の受け取り (`written`)が返っていない文字数が 1M 文字を超えたら、受け取りが返るまで送らない
- シェルが終了したあとは、何かキーを押すと再起動する (押されたキーと、終了待ちの間のキーは捨てて、二重に起動し直さない)
- WebView2 を初期化できなかったとき (ランタイムが無い・起動できないときの `COMException`)は、画面の場所に理由を文字で出す。ほかの機能は使い続けられる。`COMException` 以外の例外は、未処理例外の受け皿が受ける
- シェルの起動に失敗したとき (`Win32Exception`・`COMException`・`InvalidOperationException`)は、端末に赤字で理由を出す

## 別のウィンドウへの引き継ぎ (`IHandoverPage` / `TerminalHandover`)
- ページを別のウィンドウへ移すとき、シェル (セッション)を終了せず、ターミナルの画面 (`TerminalControl`)だけを新しいウィンドウで作り直す。WebView2 を別のウィンドウへ移さない。移すと、タスクバーは日本語入力のままなのに、英字しか入らないため
- 契約は `MmmSdk.WinUI.Components.Pages.IHandoverPage` で、ページが実装する。`PageDetacher` が、次の順で呼ぶ。実装しないページは、ページごと作り直す
  1. `PrepareHandoverAsync`: 画面を出したまま、内容を取り出す。`TerminalControl.FreezeAndCaptureAsync` が、画面への出力を止め、xterm.js から内容を受け取る
  2. `TakeHandover`: 古い画面を閉じて、`TerminalHandover` を受け取る。`TerminalControl.TakeHandover` が、止めているあいだにためた出力ごと取り出す
  3. 新しいページの `ApplyHandover`: 新しい `TerminalControl` の `InitialHandover` に渡し、すぐセッションをつなぐ
  - 2 と 3 は、UI スレッドの同じ処理の中で続ける。あいだに届いた出力を、捨てないため
- `TerminalHandover` は、画面の内容 (`Snapshot`)・そのときの列数と行数・まだ画面へ送っていない出力 (`PendingOutput`)
- 画面の内容は、`addon-serialize` の `serialize()` で、見えている範囲とスクロールの履歴を、端末へ書き込める文字列にしたもの
  - `capture` を受けた xterm.js は、空の書き込みの完了を待ってから取り出す。それまでに書き込み待ちの出力が、すべて描かれるため
  - 取り出しの返事を 3 秒待つ。超えたら、内容は引き継がず、出力だけを引き継ぐ
- 新しい画面は、準備ができて `ready` を返したとき、続きの出力より先に `restore` を送る
  - xterm.js は、取り出したときの大きさに合わせて書き込み、終わったら今の大きさへ合わせる
  - 書き込んでいる間の大きさの変更は、シェルへ伝えない。終わったときに、今の大きさを必ず伝える
- 準備の前に、さらに引き継ぐときは、前の内容と、ためた出力を、そのまま次へ渡す
- 取り出しから新しい画面へつなぐまでの、ごく短いあいだに、背景のスレッドで届く出力は、捨てられる可能性がある。画面の内容は、シェルが描き直すと整う

## アプリでの使い方
```csharp
services.AddTransient<ITerminalSession, PseudoConsoleSession>(); // 利用側ごとに 1 つ。Host の破棄時に Dispose され、シェルも終了する
```
```xml
<!-- xmlns:terminal="using:MmmSdk.WinUI.Components.Terminal" -->
<terminal:TerminalControl Session="{x:Bind ViewModel.Terminal}" UserDataFolder="{x:Bind local:AppPaths.WebView2Directory}" />
```
- `UserDataFolder` は WebView2 のデータ (キャッシュなど)の保存先。読み込まれる前に設定する。初期化のときに 1 回だけ読む。省略すると WebView2 の既定で、EXE の隣の `<EXE 名>.WebView2`。同じプロセスの WebView2 は、同じフォルダーなら同じ設定で作る必要があるので、アプリの中で 1 か所に決めて渡す。MmmTool は `AppEnvironment.WebView2Directory` = `Cache\WebView2`。ノートの表示も、同じ場所を使う。初期化は `WebView2Setup.EnsureAsync` が行い、設定は 1 か所にある。スクロールバーは、Windows 11 のアプリと同じ細い重なりの形 (`FluentOverlay`)にする (既定の形は、幅が広く上下に矢印が付くため)
- 起動するシェルを替えるときは、`Start` の前に `session.Shell = new ShellInfo(path, kind)`(WSL なら `ShellLocator.Wsl`)を設定する。画面に渡す前に決まらないときは、XAML で `Session` をつながず、決めてからコードで渡す (上の「画面」)
