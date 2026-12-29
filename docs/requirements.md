# 機能要件

## 目的
複数の開発環境を一つの GUI で操作できる。現在の変更・ブランチ・worktree が把握でき、頻繁な Git 操作をマウスで完結させる。GitHub アカウントや IDE、特定 AI 製品に依存しない。

## 機能と受入条件
| ID | 機能 | 受入条件 | マイルストーン |
|---|---|---|---|
| R01 | 接続先管理 | Local と複数の SSH alias を登録、編集、解除。起動時に全接続を強制しない。 | v0.1 |
| R02 | リポジトリ登録 | 配置済みディレクトリのパスを指定。Git で検証し、重複を検出。同一ホストに複数登録できる。登録解除はファイルを削除しない。 | v0.1 |
| R03 | worktree 検出 | linked/main を同一 repository 配下に表示し、外部で追加されたものも更新時に現れる。detached HEAD、locked/prunable、bare は誤表示しない（bare の操作は非対応表示）。 | v0.1 |
| R04 | 状態表示 | 対象 worktree の現在ブランチ、upstream、ahead/behind、変更数、staged/unstaged/untracked/conflicted を表示。未取得と clean を区別。 | v0.1 |
| R05 | 差分 | 選択ファイルの staged と unstaged を切り替え、追加・削除・行番号を表示。untracked テキストも表示、binary/巨大ファイルは明示。 | v0.1 |
| R06 | 更新 | 手動更新、選択時・アプリ復帰時の更新。外部操作を反映。選択中だけ控えめな自動更新を検討し、停止可能に。 | v0.1 |
| R07 | ステージ・コミット | ファイル単位の stage / unstage、コミットメッセージ入力。既存 staged changes を勝手に変更しない。未コミット変更があっても勝手に消さない。 | v0.2 |
| R08 | 同期 | fetch、pull（初期は fast-forward only）、push。現在の upstream と対象を明示。upstream 未設定時は明示選択。拒否・認証エラーを表示。 | v0.2 |
| R09 | ブランチ | local/remote-tracking 一覧、切替、作成、local 削除（通常は git branch -d のみ）。別 worktree 使用中の branch を表示し、その worktree に移動可能。 | v0.3 |
| R10 | シンプルな履歴 | 選択ブランチの最近のコミットをリスト表示、hash、メッセージ、作者、日時、変更ファイル・差分。グラフ不要。必要なら追加読込。 | v0.3 |
| R11 | cherry-pick | 単一コミットを選択中の worktree へ適用。source hash と target host/repository/worktree/branch を確認。対象が merge commit の場合は初期版では非対応。 | v0.3 |
| R12 | worktree 管理 | 新規作成（既存/新規 branch）、安全削除、外部変更の反映。path/branch を明示。dirty/locked/main は削除不可、強制削除なし。branch の削除とは別操作。 | v0.4 |
| R13 | 競合状態 | merge / cherry-pick / rebase など進行中状態を識別。競合ファイルを表示。対応する continue/abort は明示操作で必要に応じ提供、非対応操作は CLI に誘導。 | v0.3–0.4 |
| R14 | 外部ターミナル | Local は selected worktree を cwd として起動。SSH は選択 alias に接続し対象ディレクトリへ移動。local のみファイルマネージャーを開く。 | v0.4 |
| R15 | 設定 | ユーザー別 JSON、登録済み接続先/パス・UI 状態のみ保存。削除は登録情報のみ。認証秘密を保存しない。 | v0.1 |

## 非機能
- 初期版は Windows x64 優先。Core は OS 非依存、UI も Avalonia 共通コード。macOS arm64/Linux は将来の実機検証後に正式対応。
- 非同期ロード・キャンセル・明確な失敗表示。GUI が固まらない。接続不能ホストが他の操作を妨げない。
- status 取得時刻、未取得・取得中・古い・エラーの状態を区別。ahead/behind は最後に fetch 済みの参照に対する値であることを示す。
- 仮想化リスト/差分、出力量上限、必要な対象のみ取得。起動時の全リポジトリスキャンや常時 fetch を避ける。
- 外部ツール併用を前提にし、古い状態による誤操作を避ける。書込み前の対象再確認、終了後の更新。
- データ損失・誤送信防止優先。接続先のユーザー設定、Git hooks、Git 認証を尊重しながら UI の予期しない対話待ちを防ぐ。
