import { act, fireEvent, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { api, type ApiResult } from "../api/client";
import type { Issue, OnlineValidationResponse } from "../api/types";
import type { ValidateNavState } from "../navigation";
import { issue } from "../test-data";
import { templates } from "./templates";
import { ValidatePage } from "./ValidatePage";

// 006 T066：線上驗證的新手引導（US4 情境 3–6、FR-016、FR-017、ui-spec.md 4.4）
vi.mock("../api/client", () => ({ api: { validateText: vi.fn(), validateUpload: vi.fn() } }));
const textMock = vi.mocked(api.validateText);
const uploadMock = vi.mocked(api.validateUpload);

const minimal = templates.find((t) => t.id === "minimal")!;
const broken = templates.find((t) => t.id === "broken")!;

function response(errors: Issue[], warnings: Issue[] = [], content: string | null = "x"): ApiResult<OnlineValidationResponse> {
  return {
    kind: "ok",
    data: {
      fileName: "SKILL.md",
      content,
      result: {
        passed: errors.length === 0,
        skill:
          errors.length === 0
            ? { name: "my-first-skill", version: "1.0.0", description: "說明", owner: "@example-org/dev-team-a", targets: ["claude"], minCli: {}, scripts: [] }
            : null,
        errors,
        warnings,
      },
    },
  };
}

// 出錯練習題經 F01 引擎實測的結果（TemplateValidationTests 驗證同一份 templates.json）
const brokenResult = () =>
  response(
    [
      issue("SH-E112", { field: "version", line: 3 }),
      issue("SH-E114", { field: "owner", line: 5 }),
      issue("SH-E118", { field: "scripts[0]", line: 7 }),
    ],
    [issue("SH-W101", { field: "tags", line: 8 })],
  );

function renderPage(state?: ValidateNavState) {
  render(
    <MemoryRouter initialEntries={[{ pathname: "/validate", state }]}>
      <ValidatePage />
    </MemoryRouter>,
  );
  return {
    editor: screen.getByRole("textbox", { name: "SKILL.md 內容" }) as HTMLTextAreaElement,
    validateButton: () => screen.getByRole("button", { name: /^驗證/ }),
    templateButton: (name: string) => screen.getByRole("button", { name }),
  };
}

const checklist = () => within(screen.getByRole("complementary", { name: "必填欄位提示" }));
const fieldState = (key: string) => {
  const item = screen.getByRole("list", { name: "必填欄位" }).querySelector(`[data-field="${key}"]`)!;
  return { text: item.querySelector(".check-state")!.textContent, mark: item.querySelector(".check-mark")!.textContent, className: item.className };
};
const allStates = () => ["name", "version", "description", "owner", "targets"].map((k) => fieldState(k).text);
const activeStep = () => screen.getByRole("list", { name: "操作步驟" }).querySelector('[aria-current="step"]')!.textContent;

beforeEach(() => {
  textMock.mockReset();
  uploadMock.mockReset();
});

describe("ValidatePage initial focus (US4 情境 3)", () => {
  it("focuses 最小可用範本 when coming from 照範本寫", () => {
    renderPage({ initialFocus: "template" });
    expect(screen.getByRole("button", { name: "最小可用範本" })).toHaveFocus();
  });

  it("focuses the upload button when coming from 檢查檔案", () => {
    renderPage({ initialFocus: "upload" });
    expect(screen.getByRole("button", { name: "上傳 .md 檔" })).toHaveFocus();
  });

  it("does not move focus when opened directly", () => {
    renderPage();
    expect(document.body).toHaveFocus();
  });

  it("keeps the hidden file input out of the tab order", () => {
    renderPage();
    expect(screen.getByLabelText("上傳 .md 檔")).toHaveAttribute("tabindex", "-1");
  });
});

describe("ValidatePage templates (FR-016、US4 情境 4–5)", () => {
  it("offers the three templates and a clear button", () => {
    renderPage();
    const group = within(screen.getByRole("group", { name: "一鍵帶入範本" }));
    expect(group.getAllByRole("button").map((b) => b.textContent)).toEqual(["最小可用範本", "含腳本範本", "出錯練習題", "清空編輯區"]);
  });

  it("puts a template into an empty editor without validating", async () => {
    const { editor, validateButton } = renderPage();

    await userEvent.click(screen.getByRole("button", { name: "最小可用範本" }));

    expect(editor.value).toBe(minimal.content);
    expect(textMock).not.toHaveBeenCalled();
    expect(screen.getByText("已帶入「最小可用範本」（不會自動驗證）。請依需要修改後按下「驗證」。")).toBeInTheDocument();
    expect(screen.queryByRole("alertdialog")).toBeNull();
    expect(validateButton()).toBeEnabled();
    expect(allStates()).toEqual(Array(5).fill("尚未驗證"));
  });

  it("sends the template text unchanged when 驗證 is pressed and shows 通過", async () => {
    textMock.mockResolvedValue(response([]));
    const { validateButton } = renderPage();
    const user = userEvent.setup();

    await user.click(screen.getByRole("button", { name: "最小可用範本" }));
    await user.click(validateButton());

    expect(textMock).toHaveBeenCalledWith(minimal.content);
    expect(within(await screen.findByRole("region", { name: "驗證結果" })).getByText("通過")).toBeInTheDocument();
  });

  it("asks before overwriting; cancel keeps the text and returns focus", async () => {
    const { editor } = renderPage();
    const user = userEvent.setup();
    fireEvent.change(editor, { target: { value: "我自己的內容" } });

    const trigger = screen.getByRole("button", { name: "出錯練習題" });
    await user.click(trigger);

    const dialog = screen.getByRole("alertdialog", { name: "覆蓋目前編輯區內容？" });
    expect(dialog).toHaveAttribute("aria-modal", "true");
    expect(dialog).toHaveAccessibleDescription("編輯區目前已有內容，帶入「出錯練習題」將會取代現有文字。");
    expect(within(dialog).getByRole("button", { name: "取消" })).toHaveFocus();

    await user.click(within(dialog).getByRole("button", { name: "取消" }));
    expect(screen.queryByRole("alertdialog")).toBeNull();
    expect(editor.value).toBe("我自己的內容");
    expect(trigger).toHaveFocus();
  });

  it("closes on Escape without changing the text", async () => {
    const { editor } = renderPage();
    const user = userEvent.setup();
    fireEvent.change(editor, { target: { value: "keep" } });

    await user.click(screen.getByRole("button", { name: "含腳本範本" }));
    await user.keyboard("{Escape}");

    expect(screen.queryByRole("alertdialog")).toBeNull();
    expect(editor.value).toBe("keep");
    expect(screen.getByRole("button", { name: "含腳本範本" })).toHaveFocus();
  });

  it("traps Tab inside the dialog", async () => {
    const { editor } = renderPage();
    const user = userEvent.setup();
    fireEvent.change(editor, { target: { value: "keep" } });
    await user.click(screen.getByRole("button", { name: "最小可用範本" }));
    const dialog = within(screen.getByRole("alertdialog"));

    await user.tab();
    expect(dialog.getByRole("button", { name: "確定覆蓋" })).toHaveFocus();
    await user.tab();
    expect(dialog.getByRole("button", { name: "取消" })).toHaveFocus();
    await user.tab({ shift: true });
    expect(dialog.getByRole("button", { name: "確定覆蓋" })).toHaveFocus();
  });

  it("overwrites on confirm, clears the old result and does not validate", async () => {
    textMock.mockResolvedValue(response([]));
    const { editor, validateButton } = renderPage();
    const user = userEvent.setup();
    fireEvent.change(editor, { target: { value: "old" } });
    await user.click(validateButton());
    await screen.findByRole("region", { name: "驗證結果" });

    await user.click(screen.getByRole("button", { name: "出錯練習題" }));
    await user.click(screen.getByRole("button", { name: "確定覆蓋" }));

    expect(editor.value).toBe(broken.content);
    expect(textMock).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("region", { name: "驗證結果" })).toBeNull();
    expect(allStates()).toEqual(Array(5).fill("尚未驗證"));
  });

  it("clears the editor without asking", async () => {
    const { editor } = renderPage();
    fireEvent.change(editor, { target: { value: "something" } });

    await userEvent.click(screen.getByRole("button", { name: "清空編輯區" }));

    expect(screen.queryByRole("alertdialog")).toBeNull();
    expect(editor.value).toBe("");
    expect(screen.getByText("請輸入或上傳 SKILL.md 內容")).toBeInTheDocument();
  });
});

describe("ValidatePage required-field checklist (FR-017、US4 情境 6)", () => {
  it("only lists the fields before validation, whatever the editor contains", () => {
    const { editor } = renderPage();
    fireEvent.change(editor, { target: { value: "---\nname: x\n---\n" } });

    expect(checklist().getByText("尚未驗證。按下「驗證」後，將依 F01 驗證結果標示各欄位是否通過。")).toBeInTheDocument();
    expect(allStates()).toEqual(Array(5).fill("尚未驗證"));
    expect(fieldState("name").mark).toBe("○");
  });

  it("marks each field from the backend result", async () => {
    textMock.mockResolvedValue(brokenResult());
    const { validateButton } = renderPage();
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "出錯練習題" }));

    await user.click(validateButton());
    await screen.findByRole("region", { name: "驗證結果" });

    expect(allStates()).toEqual(["通過", "未通過", "通過", "未通過", "通過"]);
    expect(fieldState("version")).toMatchObject({ mark: "✕", className: "check-item is-fail" });
    expect(fieldState("name")).toMatchObject({ mark: "✓", className: "check-item is-pass" });
    expect(checklist().getByText("已依最新 F01 驗證結果更新：請修正標示「未通過」的欄位。")).toBeInTheDocument();
    expect(screen.getByText("失敗・3 個錯誤")).toBeInTheDocument();
    expect(within(screen.getByRole("table", { name: "警告" })).getByText("SH-W101")).toBeInTheDocument();
  });

  it("says all five passed when the result has no field errors", async () => {
    textMock.mockResolvedValue(response([], [issue("SH-W104", { field: "scripts[0]", line: 8 })]));
    const { validateButton } = renderPage();
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "含腳本範本" }));

    await user.click(validateButton());
    await screen.findByRole("region", { name: "驗證結果" });

    expect(allStates()).toEqual(Array(5).fill("通過"));
    expect(checklist().getByText("已依最新 F01 驗證結果更新：全部 5 個必填欄位皆通過。")).toBeInTheDocument();
  });

  it("cannot judge fields when the block cannot be parsed", async () => {
    textMock.mockResolvedValue(response([issue("SH-E103", { field: "（檔案）", line: 1 })]));
    const { editor, validateButton } = renderPage();
    fireEvent.change(editor, { target: { value: "no front matter" } });

    await userEvent.click(validateButton());
    await screen.findByRole("region", { name: "驗證結果" });

    expect(allStates()).toEqual(Array(5).fill("無法判斷"));
    expect(checklist().getByText("檔案或描述資訊區塊無法解析，請先修正區塊格式錯誤後再驗證。")).toBeInTheDocument();
  });

  it("goes back to 尚未驗證 with a warning once the text changes", async () => {
    textMock.mockResolvedValue(brokenResult());
    const { editor, validateButton } = renderPage();
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "出錯練習題" }));
    await user.click(validateButton());
    await screen.findByRole("region", { name: "驗證結果" });

    fireEvent.change(editor, { target: { value: broken.content.replace("v1.2", "1.2.0") } });

    expect(allStates()).toEqual(Array(5).fill("尚未驗證"));
    const banner = checklist().getByText("內容已變更，請重新按「驗證」取得最新的欄位判定。");
    expect(banner).toHaveClass("is-warn");
  });

  it("uses the uploaded file's result", async () => {
    uploadMock.mockResolvedValue(response([issue("SH-E110", { field: "owner" })], [], "---\nname: up\n---\n"));
    renderPage();

    await userEvent.upload(screen.getByLabelText("上傳 .md 檔"), new File(["---\nname: up\n---\n"], "SKILL.md"));
    await screen.findByRole("region", { name: "驗證結果" });

    expect(fieldState("owner").text).toBe("未通過");
    expect(fieldState("name").text).toBe("通過");
  });
});

describe("ValidatePage steps", () => {
  it("highlights the current step", async () => {
    let resolve!: (r: ApiResult<OnlineValidationResponse>) => void;
    textMock.mockReturnValue(new Promise((r) => (resolve = r)));
    const { editor, validateButton } = renderPage();
    expect(activeStep()).toContain("帶入範本或上傳");

    fireEvent.change(editor, { target: { value: "x" } });
    expect(activeStep()).toContain("編輯 SKILL.md 內容");

    fireEvent.click(validateButton());
    await act(async () => resolve(response([])));
    expect(activeStep()).toContain("按下「驗證」看結果");

    fireEvent.change(editor, { target: { value: "xy" } });
    expect(activeStep()).toContain("編輯 SKILL.md 內容");
  });

  it("disables upload while validating", () => {
    textMock.mockReturnValue(new Promise(() => {}));
    const { editor, validateButton } = renderPage();
    fireEvent.change(editor, { target: { value: "x" } });

    fireEvent.click(validateButton());

    expect(screen.getByRole("button", { name: "上傳 .md 檔" })).toBeDisabled();
  });
});
