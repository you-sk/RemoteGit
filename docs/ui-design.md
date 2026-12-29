# UI 仕様

## 原則
IDE ではない単一ウィンドウ。既存製品の画面を模倣せず、独自の落ち着いたデスクトップ UI。英語ラベル、システムテーマ、キーボードも基本対応するが、マウスクリック・右クリック中心。過剰なアイコンや装飾を避ける。ペイン幅変更可、長い path は省略表示と tooltip。利用者は操作対象を常に把握できる。

## レイアウト
```text
┌ RemoteGit ───────────────────────────────────────────────────┐
│ Workspaces +    local / app / feature/login    Refresh       │
├───────────────────┬───────────────────────────┬──────────────┤
│ LOCAL             │ Changes    Commits        │ Diff         │
│   app             │ Staged (1)                │ views.py     │
│     main          │   [x] settings.py        │ - old        │
│     feature/login │ Unstaged (2)              │ + new        │
│ SSH: dev          │   [ ] views.py           │              │
│   backend         │   [ ] tests.py           │              │
│     develop       │ Commit message [       ] │              │
│ SSH: lab          │ [Commit] (v0.2)          │              │
├───────────────────┴───────────────────────────┴──────────────┤
│ status / last refreshed / upstream / actions                 │
└──────────────────────────────────────────────────────────────┘
```
左は Host > Repository > Worktree ツリー。main/linked/detached/locked と状態を表す。未取得/接続不能/dirty/clean を混同しない。中央は選択 worktree の Changes または Commits（v0.3）、右はファイル差分。ブランチ一覧は専用軽量ダイアログ。ヘッダーは host、path、branch、refresh、同期操作（実装済みのみ）。ステータスに最終取得時刻・エラー。
v0.1 では未実装ボタンを操作可能な見た目で置かない。モックデータを本物と誤認させない。

## 操作
- Host: Add SSH host / Refresh / Edit / Remove registration
- Repository: Refresh worktrees / Add worktree / Remove registration
- Worktree: Select / Refresh / Switch branch / Open in Terminal / Remove worktree（linked のみ）
- File: click diff、stage/unstage checkbox は v0.2、二重 stage 状態を適切に表示。
- Commit: click diff、右クリック Cherry-pick / Copy hash。現在の対象 worktree への適用を明示確認。
- Branch: Switch / Create / Delete local branch。checkout 中の別 worktree へのジャンプ。削除は確認。
- 接続エラーや操作失敗は短い要約と展開可能な詳細。再試行、取消を明示。読み込み中も他ホストへ切替可能。
- destructive operations の確認ダイアログは host、repo、worktree path、branch を表示。暗黙の force/破棄は禁止。
- 差分は unified diff、等幅、追加/削除は色だけでなく符号も用いる。巨大差分・binary・表示上限を明示。
