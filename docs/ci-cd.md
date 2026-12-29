# Codex Cloud / GitHub Actions 方針

## 開発の流れ
1. GitHub の RemoteGit を Codex Cloud environment に割り当てる（メンテナーがアプリへのリポジトリアクセスを許可）。
2. Linux 環境で pinned .NET SDK / Git / OpenSSH を準備。依存 restore は必要な公開 NuGet ソースのみ。ネットワーク権限は環境設定に沿う。secret を setup scripts に埋めない。
3. 仕様を読み、タスクごとに branch / PR を作成。実装とテストを報告。
4. GitHub Actions の PR CI を確認し、必要なビルド成果物をダウンロード。
5. ユーザーが Windows/macOS で GUI と実 SSH を検証し、PR を修正・マージ。

## 初回実装で用意する workflow
- CI: pull_request と main push。Linux と Windows runner で dotnet restore/build/test、適切に SDK 固定。まずは標準の test project。
- Build: pull_request / workflow_dispatch で Windows x64 self-contained Release の publish output を zip 化して artifact として保存。配布は zip、インストーラーや署名は v1.0 で検討。
- macOS arm64 / Linux x64 は段階的に matrix に追加。初期は正式サポートとしない。macOS .app packaging/署名/Notarization は将来。必要に応じ framework-dependent local build でも検証。
- actions は信頼できる公式の安定版を SHA で固定することを推奨し、使用バージョンを説明。permissions: contents: read を基本に、fork PR に secrets を渡さず、pull_request_target で未信頼コードを実行しない。
- timeout、concurrency（古い同一 PR の run を停止）、成果物名に OS/arch/commit、保存期間は短め（例 7 日）を設定。実行ファイルだけでなく必要な runtime/asset を含む publish directory を梱包。
- SSH integration は CI 内のテスト用 sshd、使い捨て鍵、明示的 known_hosts を用い、ユーザーの実ホスト/認証情報へ接続しない。fixture 用の鍵を repository に持ち込まない。
- PR はビルド/テストの結果と実機未確認項目を記録。Actions の利用量/容量を意識し不要な matrix は作らない。
- 自動公開/自動マージなし。Release は明示承認後。

Bootstrap では [CI](../.github/workflows/ci.yml) と [Windows ZIP](../.github/workflows/windows.yml) を実行する。ZIP 作成前に実行ファイル、ランタイム、描画ライブラリ、フォントの存在を確認する。Windows 実機での起動確認は別途行う。

## Windows x64 のライセンス同梱

- 発行時に RemoteGit の LICENSE、[第三者通知一覧](../THIRD-PARTY-NOTICES.txt)、licenses/ を同梱する。ZIP 全体を配布する。
- Avalonia 本体と第三者通知、Inter フォントの SIL OFL、MicroCom、Tmds.DBus はリポジトリの licenses/ に収録。ANGLE、SkiaSharp、HarfBuzzSharp、.NET の通知は [WindowsNotices.targets](../src/RemoteGit.Desktop/WindowsNotices.targets) で復元済みの NuGet パッケージからコピーする。
- SDK・依存更新時は発行先の RemoteGit.Desktop.deps.json と各パッケージのライセンスを確認し、一覧の「パッケージ名/バージョン、半角空白2個、通知ファイル名（空白区切り）」と同梱ファイル、コピー元を更新する。CI は ZIP 作成前に依存ごとの記載と通知ファイルの存在を検査する。
