# Contract: SkillHub Web API

**Feature**: 006-web-ui | **Owner**: Developer | **Status**: Draft

- 位址：`http://localhost:<port>`，只聽 localhost（research R9）。
- 所有回應都是 `application/json; charset=utf-8`（靜態檔除外），UTF-8、中文不跳脫。
- 所有回應都帶安全標頭（research R8）：`Content-Security-Policy`、`X-Content-Type-Options: nosniff`、`Referrer-Policy: no-referrer`。
- Host 標頭必須是 `localhost`、`127.0.0.1` 或 `[::1]`（可帶連接埠），否則 400（ASP.NET Core Host 過濾）。
- 錯誤回應格式與錯誤碼見 [error-codes.md](./error-codes.md)。
- **任何回應都不含腳本檔案的內容**（FR-008）。

## 共用型別（TypeScript 表示，前端 `src/api/types.ts` 照抄）

```ts
type CliTarget = "claude" | "codex" | "antigravity";

// 與 F01 JSON 輸出的 issue 完全相同（001 contracts/validation-result.schema.json）
interface Issue {
  code: string;               // SH-E1xx / SH-W1xx
  severity: "error" | "warning";
  field: string;              // 例如 owner、targets[1]、（檔案）
  line: number;               // 0 代表不適用
  message: string;
  suggestion: string;
}

// 與 F01 JSON 輸出的 skill 完全相同；只有通過時才有值
interface SkillMetadata {
  name: string;
  version: string;
  description: string;
  owner: string;
  targets: CliTarget[];
  minCli: Partial<Record<CliTarget, string>>;
  scripts: string[];          // 只有路徑，沒有內容
}

interface ValidationResult {
  passed: boolean;
  skill: SkillMetadata | null;
  errors: Issue[];
  warnings: Issue[];
}

// 目錄顯示用，讀不到的欄位是 null（data-model SkillDisplayInfo）
interface SkillDisplay {
  name: string | null;
  version: string | null;
  description: string | null;
  owner: string | null;
  targets: CliTarget[];
}

interface ApiError {
  error: { code: string; message: string; suggestion: string };
}
```

## `GET /api/health`

用途：前端判斷後端是否可連線（FR-011）。

```json
{ "status": "ok", "version": "0.2.0" }
```

## `GET /api/skills`

目錄（US1、FR-002）。每次請求重新掃描與驗證。

```ts
interface CatalogResponse {
  skillsRoot: string;          // Skill 資料夾完整路徑（顯示用）
  skillsRootExists: boolean;   // false 時 skills 為 []
  skills: SkillSummary[];      // 依 path 序數排序
}

interface SkillSummary {
  path: string;                // 唯一識別碼，例如 "pr-check/SKILL.md"
  display: SkillDisplay;
  passed: boolean;
  errorCount: number;
  warningCount: number;        // 含 SH-W105
  hasDuplicateName: boolean;   // 有 SH-W105 時為 true（前端顯示「名稱重複」標籤）
}
```

範例：

```json
{
  "skillsRoot": "C:/repo/skills",
  "skillsRootExists": true,
  "skills": [
    {
      "path": "broken/SKILL.md",
      "display": { "name": null, "version": null, "description": null, "owner": null, "targets": [] },
      "passed": false, "errorCount": 1, "warningCount": 0, "hasDuplicateName": false
    },
    {
      "path": "pr-check/SKILL.md",
      "display": { "name": "pr-check", "version": "1.2.0", "description": "提交 PR 前執行檢查",
                   "owner": "@example-org/dev-team-a", "targets": ["claude", "codex", "antigravity"] },
      "passed": true, "errorCount": 0, "warningCount": 0, "hasDuplicateName": false
    }
  ]
}
```

## `GET /api/skill?path=<相對路徑>`

詳細頁（US2、FR-004）。`path` 必須與目錄中某一筆的 `path` 完全相同（序數比較），否則 404 SH-E201（research R4）。

```ts
interface SkillDetailResponse {
  path: string;
  display: SkillDisplay;
  result: ValidationResult;    // F01 結果，含 SH-W105
  body: string | null;         // 指令內容（Markdown 原文）；描述資訊無法解析時為 null
  source: {
    status: "ok" | "empty" | "notUtf8" | "unreadable";
    text: string | null;       // status 為 ok 時才有值；前端在驗證失敗時以附行號方式顯示
  };
}
```

- `result.skill.scripts` 只有路徑。後端不讀腳本內容，也不回傳。
- `body` 與 `source.text` 是 SKILL.md 本身的內容，前端只能以安全方式呈現（[ui-pages.md](./ui-pages.md)）。

## `POST /api/validate`

線上驗證貼上的文字（US3、FR-005–FR-007）。

- Request：`Content-Type: application/json`，`{ "content": "<SKILL.md 全文>" }`。
- 檢查順序：JSON 格式（SH-E204）→ UTF-8 位元組數 > 1,048,576（SH-E202）→ 含 `\u0000`（SH-E203）→ 驗證。
- 請求本體超過 Kestrel 上限（2 MiB）時，Kestrel 拋出的 `BadHttpRequestException`（413）也一律轉成 **413 SH-E202**，不會變成 500 SH-E299。
- Response 200：

```ts
interface OnlineValidationResponse {
  fileName: string;            // 貼上時固定 "SKILL.md"
  content: string | null;      // 可用 UTF-8 解碼的內容；貼上時就是原內容
  result: ValidationResult;    // SyntaxOnly 模式：腳本存在性改成 SH-W104
}
```

## `POST /api/validate/upload`

線上驗證上傳的檔案（US3 情境 3）。

- Request：`multipart/form-data`，只能有一個檔案欄位 `file`。
- 檢查順序：恰好一個檔案、副檔名 `.md`（不分大小寫）（SH-E203）→ 大小（SH-E202）→ 空位元組（SH-E203，UTF-16／32 BOM 例外）→ 驗證。
- Response 200：同 `OnlineValidationResponse`，`fileName` 是上傳的檔名（只取檔名，不含路徑）；檔案不是 UTF-8 時 `content` 為 null，`result` 含 SH-E102。0 byte 的 `.md`：200，`result` 含 SH-E101，`content` 為 `""`。

## `GET /api/docs/skill-format`

格式說明（FR-013）。內容是內嵌的 F01 `contracts/skill-format.md`。

```json
{ "title": "Skill 來源格式（作者說明）", "markdown": "# Contract: Skill 來源格式..." }
```

## 靜態檔與路由

- `/`、`/skill`、`/validate`、`/docs/skill-format` 及其他非 `/api/` 開頭的路徑：回傳 `wwwroot/index.html`（SPA 路由）。
- `/api/` 開頭但不存在的路徑：HTTP 404，錯誤碼 `SH-E204`（請求格式不正確）。不會回傳 `index.html`。
- 靜態檔只從 `wwwroot/` 提供；Skill 資料夾**不**對外提供靜態檔（腳本檔不能經由網址下載，FR-008）。
