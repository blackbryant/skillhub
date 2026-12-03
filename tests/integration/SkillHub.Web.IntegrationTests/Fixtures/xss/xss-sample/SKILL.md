---
name: xss-sample
version: 1.0.0
description: "<script>window.__xss=1</script> XSS 測試樣本（只用來確認畫面不會執行）"
owner: "@example-org/dev-team-a"
targets: [claude]
---
# XSS 測試樣本

以下內容都必須以文字顯示，不能在瀏覽器執行（SC-005）。

<script>window.__xss=1</script>

<img src=x onerror="window.__xss=1">

<svg onload="window.__xss=1"></svg>

[javascript 連結](javascript:window.__xss=1)

[data 連結](data:text/html,<script>window.__xss=1</script>)

![javascript 圖片](javascript:window.__xss=1)

![data 圖片](data:image/svg+xml,<svg onload=window.__xss=1>)

[正常連結](https://example.com/docs)
