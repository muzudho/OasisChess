# OasisChess

ゲームオアシス向けのチェス GUI。v0.2.0 では外部プレイルーム［チェスローカルマッチ］として、人間対 UCI エンジン、UCI エンジン同士の対局ができます。従来の１台の PC を使う人間同士の対局も残しています。C#、.NET 8、MonoGame DesktopGL を使用します。

## チェスローカルマッチ

プレイルームを開かずに連続対局する［チェスローカル対局コネクター］は [connectors/Local](connectors/Local/README.md) を参照してください。ロビーの［接続状況］から停止・観戦できます。

1. [KifuwarabeChessBlik の Release](https://github.com/muzudho/KifuwarabeChessBlik/releases/tag/v0.1.0) の Windows x64 ZIP をフォルダーごと展開します。
2. ゲームオアシスの［エンジン登録］で、展開した `KifuwarabeChessBlik.exe` を登録します。作業フォルダーは EXE のフォルダー、引数は空欄です。
3. OasisChess の配布 ZIP を固定のフォルダーへ展開し、`Register-GameOasis.cmd` を実行します。手動なら、ゲームオアシスの［ローカルアプリ登録］で `local-app.json` を選択します。
4. ゲームオアシス 4.6.0 以降のロビーにある［チェスローカルマッチ］を開きます。表示が更新されなければロビーを開き直してください。
5. 白番と黒番に［あなた（人間）］またはエンジンを選び、１手の思考時間・最大手数を決めて［対局をはじめる］を押します。

ゲームオアシスから起動すると、公開の `LocalApplicationRequest` で渡された登録エンジン・コンピューターエントリーを使います。エントリーのオプションは UCI の `setoption` で送ります。対応しないオプションを黙って無視せず、開始時にエラーとします。UCI はオプションの実効値を返す標準応答を持たないため、適用要求と通信記録を保存します。

両側に同じ EXE を選んでも、白黒で独立したプロセスを起動します。プロトコル未確認の登録も選べますが、開始時の `uci` / `uciok`、`isready` / `readyok` で利用可否を確認します。GTP・USI 等だけが確認済みの候補はプレイルームの候補から除きます。

単独では `Start-LocalMatch.cmd`、または `OasisChess.exe --local-match` で開きます。この場合はゲームオアシスのエンジン一覧を読み込みます。［EXE追加］でも選べますが、その操作はゲームオアシスの登録一覧を変更しません。エンジン本体は別配布で、OasisChess には同梱しません。

対局中の N キー・［対局を停止］は２回確認で中断します。ウィンドウを閉じた場合もエンジンを停止します。終了時は `stop` / `quit` を送り、応答しない場合は子プロセスごと終了します。ロビーを閉じても、このプレイルームの対局は継続します。

棋譜は `%LOCALAPPDATA%/OasisChess/LocalMatch/Records/日時-ID/` に毎手保存します。`game.pgn`、UCI 着手・設定・終局理由・エンジン名・プロセス ID・本体 SHA-256 を含む `game.json`、白黒別の `white-uci.log` / `black-uci.log` が残ります。ログは各4 Mi文字程度までです。初期化は最大２分、着手は設定時間＋５秒まで待ちます。初期化・通信エラー・中断は勝敗を付けず `*` として保存し、非合法な `bestmove` は手番側の反則負けです。

詰み、ステイルメイト、５回反復、75手ルール、代表的な戦力不足、設定手数上限で終局します。最大手数は白黒それぞれの着手を１手と数えます。持ち時間制の対局時計、申告引き分け、全デッドポジション検出、リーグ・自動昇格、PGN ファイルの読込は未実装です。

## 開発・配布・プレイルーム登録

```powershell
dotnet run -c Release -- --local-match
./scripts/Publish-LocalMatch.ps1 -Register
```

配布スクリプトはランタイム同梱の Windows x64 フォルダー、ZIP、SHA-256 を `artifacts/` に作ります。`-Register` はその配布フォルダーをプレイルームとして登録します。既存の他のプレイルームとエンジン登録は維持します。登録後に配布フォルダーを移動した場合は登録し直してください。出力先が存在する場合は上書きせず停止します。

作業ドライブの空きが少ない場合は、`-Destination C:/任意の新規フォルダー -BuildOutput C:/任意のビルドフォルダー` で配布先とビルド出力先を別ドライブへ変更できます。

登録先の既定は `%LOCALAPPDATA%/KifuwarabeGo2026`。別の設定を使う場合は `-DataDirectory <設定フォルダー>`、または EXE の `--register-with-game-oasis --data-directory <設定フォルダー>` を使います。`GAMEOASIS_DATA_DIRECTORY` 環境変数にも対応します。OasisRenju と同じ Game Oasis の公開起動契約を `Integration/LocalApplication.cs` に同梱し、`local-app.json` と `--game-oasis-launch <要求ファイル>` で起動します。他のゲームオアシスのリポジトリーを取得せずにビルドできます。

画面なしのエンジン対局も同じ対局処理を使います。例の JSON の EXE パスを変更して実行します。

```powershell
dotnet run -c Release -- --local-match --headless --config examples/local-match.example.json
```

## 起動

Windows と .NET 8 以降の SDK を用意して、このリポジトリーを取得してください。`dotnet build -c Release` で NuGet の公開依存パッケージを復元してビルドできます。

.NET SDK が入った環境で、このフォルダーから `dotnet run -c Release` を実行します。

- 駒と移動先を順番にクリックします。昇格する駒は盤上の４択から選びます。
- 棋譜をクリックするか、左右キーで１手ずつ移動します。Home で初手の前、End で最新局面に戻ります。続きを指すときは最新局面に戻ってください。
- F で盤を反転します。新しい対局は N またはボタンで２回確認します。Esc で選択や確認を解除します。
- 人間同士モードの棋譜はメモリー上だけに保持し、新規対局や終了時に消えます。ローカルマッチは上記の保存先へ記録します。

キャスリング、アンパッサン、昇格、王手、詰み、ステイルメイト、同一局面５回、75手ルール、代表的な戦力不足を判定します。

## 動作確認

リポジトリー直下で `dotnet run -c Release -- --check` を実行すると、初期局面の perft(4) と Kiwipete の perft(3)、着手、棋譜移動、反転、エンジン手番中の操作制限を検査し、`bin/preview.png` と `bin/match-preview.png` を生成します。`--capture-room bin/setup-preview.png` で設定画面を保存します。`dotnet run -c Release -- --smoke` は実際のウィンドウで１フレーム描画して終了します。

```powershell
dotnet run --project tests/OasisChess.MatchChecks.csproj -c Release -- ../KifuwarabeChessBlik/artifacts/KifuwarabeChessBlik-v0.1.0-win-x64/KifuwarabeChessBlik.exe
```

対局検査は不正着手・応答欠落・異常終了・タイムアウト・初期化中止・人間の着手・エントリーオプション・プレイルーム登録の保存互換・子プロセス回収を確認します。引数に実エンジンを指定すると、同一 EXE の白黒別プロセスによる８手の対局と PGN・通信ログ保存も検査します。

`--local-match --config <JSON> --match-smoke <PNG>` はエンジン同士の設定を使って実際の盤面ウィンドウで対局し、終局・エンジン停止後に画面を保存して終了します。自動の描画結合検査用です。

## ライセンスと公開対象

このリポジトリーのソースコードは [MIT License](LICENSE) です。Game Oasis の起動契約も同じ MIT License で同梱しています。MonoGame 等の依存ライブラリーには、それぞれのライセンスが適用されます。

個人用チャット記録（`docs/owner-*/`）、IDE 設定、秘密鍵、`.env`、`*.local.json`、対局ログ、生成した配布物は Git の対象から除いています。設定例のパスは利用環境に合わせて変更してください。
