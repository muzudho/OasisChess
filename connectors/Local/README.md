# チェスローカル対局コネクター v0.1.1

ゲームオアシス 4.6.1 以降で動く外部コネクターです。OasisRenju の構成を参考に、プレイルームのウィンドウを開かずに UCI エンジン同士の連続対局を行います。

## 登録して使う

1. Windows x64 用 ZIP を固定のフォルダーへすべて展開します。ランタイム同梱です。
2. ゲームオアシスの［コネクター登録］で `OasisChess.Connectors.Local.Host.exe` を選びます。`connector.json` と GUI DLL も同じフォルダーに置いてください。
3. ［チェスローカル対局コネクター］を開き、白・黒の欄をクリックして、登録済みエンジンまたはコンピューターエントリーを選びます。開始時に UCI 対応を確認します。
4. ［連続対局を開始］を押します。ロビーや［接続状況］へ戻っても対局は続きます。［接続状況］から停止・観戦できます。ゲームオアシス本体の終了時は対局とエンジンを停止します。

Blik は別配布です。ゲームオアシスの［エンジン登録］へ先に登録してください。同じ EXE を白黒に選んでも別々のプロセスで動作します。エントリーのオプションは UCI `setoption` で送ります。リモート接続用のログイン・パスワードは使用しません。

## 設定と記録

既定は１手１秒、最大512手、初回はすぐ開始、以降は30分±２分の間隔、白黒を毎局交換します。間隔は前局の終了とエンジン停止を確認した時点から数えます。

停止中に［設定 JSON を読み込む］から `settings.example.json` を編集したファイルを指定できます。保存先は実環境の絶対パスへ変更してください。`maxGames` は１回の開始で実行する局数、0 は停止するまで継続です。`maxPlies` は白黒それぞれの着手を１手と数えます。

設定の通常保存先は `%LOCALAPPDATA%/OasisChess/Connector/settings.local.json`、対局の保存先は `%LOCALAPPDATA%/OasisChess/Connector/Records/`。ゲームオアシスが `GAMEOASIS_DATA_DIRECTORY` を使う場合、設定はその下の `ChessConnector/settings.local.json` です。

棋譜は各対局の `game.pgn` と `game.json`、通信は白黒別のログへ保存します。`connector-state.json` に完了局数と次局予定を保存し、同じエンジン・オプション・対局条件で再開すると次局予定を引き継ぎます。過ぎた予定をまとめて実行しません。中断した対局は `*` で保存し、完了局数に含めず、再開時は新しい対局を行います。通信エラー時は停止してエラーを表示します。保存先が同じコネクターの二重起動は拒否します。

観戦は同じ worker の盤面を表示するだけです。観戦の開閉や画面更新は対局進行へ影響しません。画面を閉じても保持する点が、独立した［チェスローカルマッチ］プレイルームとの違いです。

これは連続対局用の初版です。順位表・自動昇格・ソース監視・候補の自動更新・持ち時間制の時計・対局中のエンジン差し替えには未対応です。将棋・連珠等の登録や設定は変更しません。

## 開発・検証

GUI モジュールは、実際のゲームオアシス配布版の公開契約 DLL を参照してビルドします。同名の契約型を独自定義せず、プラットフォームの DLL をパッケージへ重複配置しません。対局処理はプレイルームと同じ `LocalMatch` / `UciClient` / `Position` を共有ソースとして使用します。

```powershell
./scripts/Publish-LocalConnector.ps1 -HostDirectory <GameOasis配布フォルダー>
dotnet run --project connectors/Local/Checks -c Release -p:HostDirectory=<GameOasis配布フォルダー> -- <コネクター配布フォルダー> <Blik.exe> <GameOasis配布フォルダー>
```

コアと標準入出力ホストは GUI に依存せず、単独でもビルドできます。標準入出力ホストの `--connector-info` は登録情報を１行の JSON で返します。`--config <JSON>` は `white` / `black` に `name`, `executable`, `arguments`, `workingDirectory`, `options` を指定して対局し、stdin の `stop` または EOF で停止します。stdout は JSON 状態通知専用です。

ソースは MIT License。ゲームオアシスの GUI 契約と描画ライブラリーはホストが提供し、同梱 .NET ランタイムのライセンスは `licenses/` にあります。

## 棋譜保存場所の通知

コネクターを開くか対局を開始すると、`reports/oasischess-connector/record-folders.json` をロビーのデータフォルダーへ出力します。対応版の Game Oasis は［棋譜保存場所一覧］に表示します。対局を始めず出力するには、ホストに `--report-record-folders --config <JSON>` を指定します。

ソースからビルドする場合は、隣に Game Oasis のリポジトリー `KifuwarabeGo2026` を配置します。共有出力コードを含むコミット `db5735c` 以降を使用してください。