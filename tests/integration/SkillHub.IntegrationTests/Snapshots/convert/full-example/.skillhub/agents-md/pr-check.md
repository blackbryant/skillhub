<!-- skillhub:pr-check -->
<!-- pr-check 1.2.0｜由 SkillHub 產生，請勿手動修改 -->
## pr-check

提交 PR 前執行編譯、xUnit 與 OWASP 檢查清單

# PR 自檢

提交 PR 前，請依序執行：
1. `dotnet build`，確認沒有警告。
2. `dotnet test`，確認全部通過。
3. 對照 OWASP Top 10 檢查清單，逐項確認本次變更。
<!-- /skillhub:pr-check -->
