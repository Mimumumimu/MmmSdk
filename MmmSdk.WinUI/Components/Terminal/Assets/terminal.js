// xterm.js とホスト (C# 側 WebView2)の橋渡し。
// ホスト → JS : { type: "output", data } / { type: "focus" } / { type: "submit", data } / { type: "capture", id } / { type: "restore", data, cols, rows }
// JS → ホスト : { type: "ready", cols, rows } / { type: "input", data } / { type: "resize", cols, rows } / { type: "written", length } / { type: "snapshot", id, data, cols, rows }
(() => {
    "use strict";

    const host = window.chrome.webview;

    // 記号用のフォント (index.html の TermSymbols)を先に読み込む。
    // xterm.js は、字を初めて描くときに幅を測って覚えるので、読み込みが間に合わないと、別のフォントの幅で覚えてしまうため
    document.fonts.load("14px TermSymbols", "①↻")
        .catch(error => console.error("記号用のフォントを読み込めませんでした", error));

    const term = new Terminal({
        fontFamily: "'Cascadia Mono', TermSymbols, Consolas, 'BIZ UDGothic', 'MS Gothic', monospace",
        fontSize: 14,
        cursorBlink: true,
        scrollback: 10000,
        theme: {
            background: "#0c0c0c",
            foreground: "#cccccc",
        },
    });

    const fit = new FitAddon.FitAddon();
    term.loadAddon(fit);
    // 画面の内容 (見えている範囲とスクロールの履歴)を文字列にして、別のウィンドウの端末へ引き継ぐために使う
    const serializer = new SerializeAddon.SerializeAddon();
    term.loadAddon(serializer);
    term.open(document.getElementById("terminal"));
    fit.fit();

    // Ctrl+C: 選択中ならコピー、選択が無ければ通常どおり中断 (^C)を送る
    // Ctrl+V: 端末へ ^V を送らず、ブラウザの貼り付け (xterm の paste 処理)に任せる
    term.attachCustomKeyEventHandler(e => {
        if (e.type !== "keydown" || !e.ctrlKey || e.shiftKey || e.altKey) {
            return true;
        }
        if (e.key === "c" && term.hasSelection()) {
            // 書き込めたときだけ選択を解除する (拒否されたら選択を残して、コピーされていないと分かるようにする)
            navigator.clipboard.writeText(term.getSelection())
                .then(() => term.clearSelection())
                .catch(error => console.error("クリップボードへ書き込めませんでした", error));
            return false;
        }
        if (e.key === "v") {
            return false;
        }
        return true;
    });

    term.onData(data => host.postMessage({ type: "input", data }));
    // 引き継ぎの内容を書き戻している間は、大きさの変更をホストへ伝えない (シェルの画面の大きさを、一時的に変えないため)
    let restoring = false;
    term.onResize(({ cols, rows }) => {
        if (!restoring) {
            host.postMessage({ type: "resize", cols, rows });
        }
    });

    // サイズ変更の通知は 1 フレームに 1 回にまとめる。ドラッグ中に fit() を連打せず、onResize は、列・行が実際に変わったときだけ ConPTY へ伝える
    let fitScheduled = false;
    new ResizeObserver(() => {
        if (fitScheduled) {
            return;
        }
        fitScheduled = true;
        requestAnimationFrame(() => {
            fitScheduled = false;
            fit.fit();
        });
    }).observe(document.body);

    // 最後にシェルの出力を受け取った時刻 (送信時に、CLI の処理が落ち着いたかの判断に使う)
    let lastOutputAt = 0;

    // 送信の待ち方: 貼り付け後、CLI が一度画面を書き換え、その出力が QUIET_MS 途切れたら Enter を送る。待つ時間は最低 MIN_WAIT_MS、最長 MAX_WAIT_MS。
    // 長い貼り付けを CLI がまとめて「[Pasted text …]」に置き換える場合、置き換えの描画より先に Enter が届くと
    // 確定されないため、貼り付け後の出力が来る前は待ち続ける
    const MIN_WAIT_MS = 150;
    const QUIET_MS = 200;
    const MAX_WAIT_MS = 2000;
    // 合図の文字列を待っている間の上限。合図が出ないまま MAX_WAIT_MS まで待たないためで、CLI は貼り付けの取り込みを 0.3 秒ほどで終える
    const MARKER_MAX_WAIT_MS = 1000;
    const POLL_MS = 30;
    // 合図の探索に使う、貼り付け後の出力の最大の文字数 (後ろから数える)
    const MARKER_BUFFER_CHARS = 20000;

    // 出力から、制御文字 (色・カーソル移動などのエスケープシーケンス)と空白を除く。
    // CLI は、文字の途中に制御文字を挟んで描くことがあるので、合図の探索は、この形に直した文字列どうしで比べる
    const normalizeOutput = text => text
        .replace(/\x1b\][^\x07\x1b]*(?:\x07|\x1b\\)/g, "")
        .replace(/\x1b\[[0-?]*[ -/]*[@-~]/g, "")
        .replace(/\x1b[@-Z\\-_]/g, "")
        .replace(/\s+/g, "");

    // テキストを貼り付けとして入力 (CLI が対応していればブラケットペースト)し、Enter で確定する。
    // CLI は貼り付けの処理中に届いた Enter を本文の一部 (改行)として扱うことがあるため、
    // 貼り付けへの反応 (画面の書き換え)が落ち着くのを待ってから Enter を送る。
    // 合図の文字列 (marker)が渡されたときは、それが出力に現れるまで (MAX_WAIT_MS まで)待つ
    /** 送信の完了を待っている合図の文字列と、それが出力に現れたか (待っていなければ null) */
    let pendingMarker = null;
    let markerSeen = false;
    /** 合図の探索に使う、貼り付け後の出力 (合図を待っている間だけ貯める) */
    let markerBuffer = "";

    const submit = (text, marker) => {
        const pastedAt = performance.now();
        pendingMarker = marker ?? null;
        markerSeen = false;
        markerBuffer = "";
        term.paste(text);

        const timer = setInterval(() => {
            const now = performance.now();
            const elapsed = now - pastedAt;
            const quiet = lastOutputAt > pastedAt && now - lastOutputAt >= QUIET_MS;
            const ready = pendingMarker === null || markerSeen;
            // 合図を待っている間 (まだ出ていない)は、短い上限で打ち切る
            const limit = pendingMarker !== null && !markerSeen ? MARKER_MAX_WAIT_MS : MAX_WAIT_MS;
            if ((elapsed >= MIN_WAIT_MS && quiet && ready) || elapsed >= limit) {
                clearInterval(timer);
                pendingMarker = null;
                markerBuffer = "";
                host.postMessage({ type: "input", data: "\r" });
            }
        }, POLL_MS);
    };

    // Kiro などの TUI は、本物のカーソルを隠し、入力位置を反転表示の 1 マス (偽のカーソル)で描く。
    // 本物のカーソルは描き終えた行の末尾に置きっぱなしになり、IME の変換候補がそこに出てしまう。
    // そこで、カーソルが隠れていて反転表示のマスが 1 つ (全角なら 2 マス)だけのときは、
    // 本物のカーソルをそのマスへ移す。次の出力を書く前に元の位置へ戻す (アプリの相対移動を狂わせないため)
    let cursorHidden = false;
    for (const final of ["h", "l"]) {
        term.parser.registerCsiHandler({ prefix: "?", final }, params => {
            if (params.includes(25)) {
                cursorHidden = final === "l";
            }
            return false;
        });
    }

    /** 偽のカーソルへ移す前の、本物のカーソルの位置 (移していないときは null) */
    let parkedFrom = null;
    let pendingWrites = 0;
    const scanCell = term.buffer.active.getNullCell();

    /** 反転表示のマスが 1 つ (全角は 2 マス)だけのとき、その位置を返す。そうでなければ null */
    const findFakeCursor = () => {
        const buffer = term.buffer.active;
        let found = null;
        let count = 0;
        for (let y = 0; y < term.rows; y++) {
            const line = buffer.getLine(buffer.baseY + y);
            if (!line) {
                continue;
            }
            for (let x = 0; x < term.cols; x++) {
                const cell = line.getCell(x, scanCell);
                if (cell && cell.getWidth() > 0 && cell.isInverse() !== 0) {
                    if (++count > 2) {
                        return null;
                    }
                    found ??= { x, y };
                }
            }
        }
        return found;
    };

    const moveCursorToFakeCursor = () => {
        if (!cursorHidden || parkedFrom) {
            return;
        }
        const fake = findFakeCursor();
        const buffer = term.buffer.active;
        if (!fake || (fake.x === buffer.cursorX && fake.y === buffer.cursorY)) {
            return;
        }
        parkedFrom = { x: buffer.cursorX, y: buffer.cursorY };
        term.write(`\x1b[${fake.y + 1};${fake.x + 1}H`);
    };

    const restoreCursor = () => {
        if (!parkedFrom) {
            return;
        }
        const { x, y } = parkedFrom;
        parkedFrom = null;
        term.write(`\x1b[${y + 1};${Math.min(x, term.cols - 1) + 1}H`);
    };

    host.addEventListener("message", e => {
        const message = e.data;
        switch (message.type) {
            case "output":
                lastOutputAt = performance.now();
                if (pendingMarker !== null && !markerSeen) {
                    // 出力のかたまりの境目や制御文字で合図が分かれても見つかるよう、貼り付け後の出力をつなげて、制御文字と空白を除いて探す
                    markerBuffer = (markerBuffer + message.data).slice(-MARKER_BUFFER_CHARS);
                    markerSeen = normalizeOutput(markerBuffer).includes(normalizeOutput(pendingMarker));
                }
                restoreCursor();
                pendingWrites++;
                // 描画が終わったら、その文字数をホストへ返す (ホストは未返却が多いと出力を送らず待つ)
                term.write(message.data, () => {
                    host.postMessage({ type: "written", length: message.data.length });
                    if (--pendingWrites === 0) {
                        moveCursorToFakeCursor();
                    }
                });
                break;
            case "focus":
                term.focus();
                break;
            case "submit":
                submit(message.data, message.marker);
                break;
            case "capture":
                // 書き込み待ちの出力がすべて描かれてから、画面の内容を取り出す (空の書き込みの完了が、それまでの書き込みの完了のあとに来る)
                term.write("", () => host.postMessage({
                    type: "snapshot",
                    id: message.id,
                    data: serializer.serialize(),
                    cols: term.cols,
                    rows: term.rows,
                }));
                break;
            case "restore":
                // 取り出したときの大きさに合わせて書き戻し、終わったら今の大きさへ合わせる。
                // 終わりに、今の大きさをホストへ必ず伝える (書き戻している間の大きさの変更は、伝えていないため)
                restoring = true;
                term.resize(message.cols, message.rows);
                term.write(message.data, () => {
                    restoring = false;
                    fit.fit();
                    host.postMessage({ type: "resize", cols: term.cols, rows: term.rows });
                });
                break;
        }
    });

    host.postMessage({ type: "ready", cols: term.cols, rows: term.rows });
})();
