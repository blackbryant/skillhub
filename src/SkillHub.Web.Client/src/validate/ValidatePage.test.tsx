import { act, fireEvent, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { api, type ApiResult } from "../api/client";
import type { OnlineValidationResponse } from "../api/types";
import { issue } from "../test-data";
import { ValidatePage } from "./ValidatePage";

// 006 T051：線上驗證頁（US3 情境 1–8）
vi.mock("../api/client", () => ({ api: { validateText: vi.fn(), validateUpload: vi.fn() } }));
const textMock = vi.mocked(api.validateText);
const uploadMock = vi.mocked(api.validateUpload);

const VALID = "---\nname: pr-check\n---\n";

const passed = (content: string | null = VALID, warnings = [] as ReturnType<typeof issue>[]): ApiResult<OnlineValidationResponse> => ({
  kind: "ok",
  data: {
    fileName: "SKILL.md",
    content,
    result: {
      passed: true,
      skill: {
        name: "pr-check",
        version: "1.0.0",
        description: "提交 PR 前執行檢查",
        owner: "@example-org/dev-team-a",
        targets: ["claude", "codex"],
        minCli: {},
        scripts: [],
      },
      errors: [],
      warnings,
    },
  },
});

const failed = (errors: ReturnType<typeof issue>[], content: string | null = "x", fileName = "SKILL.md"): ApiResult<OnlineValidationResponse> => ({
  kind: "ok",
  data: { fileName, content, result: { passed: false, skill: null, errors, warnings: [] } },
});

function renderPage() {
  render(
    <MemoryRouter>
      <ValidatePage />
    </MemoryRouter>,
  );
  return {
    editor: screen.getByRole("textbox", { name: "SKILL.md 內容" }) as HTMLTextAreaElement,
    button: () => screen.getByRole("button", { name: /驗證/ }),
    upload: screen.getByLabelText("上傳 .md 檔") as HTMLInputElement,
  };
}

const setText = (editor: HTMLTextAreaElement, value: string) => fireEvent.change(editor, { target: { value } });

beforeEach(() => {
  textMock.mockReset();
  uploadMock.mockReset();
});

afterEach(() => {
  vi.useRealTimers();
});

describe("ValidatePage", () => {
  it("disables the button and hints when the editor is blank", () => {
    const { editor, button, upload } = renderPage();

    expect(button()).toBeDisabled();
    expect(screen.getByText("請輸入或上傳 SKILL.md 內容")).toBeInTheDocument();
    expect(upload).toHaveAttribute("accept", ".md");
    setText(editor, "   \n  ");
    expect(button()).toBeDisabled();
    setText(editor, VALID);
    expect(button()).toBeEnabled();
    expect(screen.queryByText("請輸入或上傳 SKILL.md 內容")).toBeNull();
  });

  it("does not send content over 1 MB", async () => {
    const { editor, button } = renderPage();
    setText(editor, "中".repeat(349_526));

    await userEvent.click(button());

    expect(textMock).not.toHaveBeenCalled();
    expect(screen.getByText("內容超過 1 MB（1,048,576 bytes）上限")).toBeInTheDocument();
  });

  it("shows validating state and then the passing result", async () => {
    let resolve!: (r: ApiResult<OnlineValidationResponse>) => void;
    textMock.mockReturnValue(new Promise((r) => (resolve = r)));
    const { editor, button } = renderPage();
    setText(editor, VALID);

    await userEvent.click(button());
    expect(screen.getByRole("button", { name: "驗證中…" })).toBeDisabled();
    expect(textMock).toHaveBeenCalledWith(VALID);
    await act(async () => resolve(passed()));

    const result = screen.getByRole("region", { name: "驗證結果" });
    expect(within(result).getByText("通過")).toBeInTheDocument();
    expect(within(result).getByText("pr-check")).toBeInTheDocument();
    expect(within(result).getByText("1.0.0")).toBeInTheDocument();
    expect(within(result).getByText("@example-org/dev-team-a")).toBeInTheDocument();
    expect(within(result).getByText("Claude")).toBeInTheDocument();
    expect(within(result).getByText("Codex")).toBeInTheDocument();
    expect(button()).toBeEnabled();
  });

  it("shows the error table when validation fails", async () => {
    textMock.mockResolvedValue(failed([issue("SH-E110", { field: "owner" }), issue("SH-E112", { field: "version", line: 3 })]));
    const { editor, button } = renderPage();
    setText(editor, "x");

    await userEvent.click(button());

    expect(await screen.findByText("失敗・2 個錯誤")).toBeInTheDocument();
    const table = screen.getByRole("table", { name: "錯誤" });
    expect(within(table).getByText("SH-E110")).toBeInTheDocument();
    expect(within(table).getByText("SH-E112")).toBeInTheDocument();
  });

  it("shows the SH-W104 warning", async () => {
    textMock.mockResolvedValue(
      passed(VALID, [issue("SH-W104", { field: "scripts[0]", line: 7, message: "線上驗證無法確認腳本檔案「scripts/run.ps1」是否存在" })]),
    );
    const { editor, button } = renderPage();
    setText(editor, VALID);

    await userEvent.click(button());

    const warnings = await screen.findByRole("table", { name: "警告" });
    expect(within(warnings).getByText(/線上驗證無法確認腳本檔案/)).toBeInTheDocument();
  });

  it("puts an uploaded .md into the editor, shows the result and allows editing again", async () => {
    uploadMock.mockResolvedValue(failed([issue("SH-E110")], "---\nname: uploaded\n---\n", "mine.md"));
    textMock.mockResolvedValue(passed("edited"));
    const { editor, button, upload } = renderPage();
    const user = userEvent.setup();

    await user.upload(upload, new File(["---\nname: uploaded\n---\n"], "mine.md", { type: "text/markdown" }));

    expect(uploadMock).toHaveBeenCalledTimes(1);
    expect(await screen.findByText("失敗・1 個錯誤")).toBeInTheDocument();
    expect(editor.value).toBe("---\nname: uploaded\n---\n");
    expect(screen.getByText(/mine\.md/)).toBeInTheDocument();

    setText(editor, "edited");
    await user.click(button());
    expect(textMock).toHaveBeenCalledWith("edited");
    expect(within(await screen.findByRole("region", { name: "驗證結果" })).getByText("通過")).toBeInTheDocument();
  });

  it("rejects non-.md uploads in the browser", async () => {
    const { upload } = renderPage();
    const user = userEvent.setup({ applyAccept: false });

    await user.upload(upload, new File(["x"], "SKILL.txt", { type: "text/plain" }));

    expect(uploadMock).not.toHaveBeenCalled();
    expect(screen.getByText("只接受副檔名為 .md 的單一文字檔")).toBeInTheDocument();
  });

  it("rejects uploads over 1 MB in the browser", async () => {
    const { upload } = renderPage();
    const big = new File(["a".repeat(1_048_577)], "SKILL.md", { type: "text/markdown" });

    await userEvent.upload(upload, big);

    expect(uploadMock).not.toHaveBeenCalled();
    expect(screen.getByText("內容超過 1 MB（1,048,576 bytes）上限")).toBeInTheDocument();
  });

  it("shows SH-E101 and an empty editor for a 0-byte upload", async () => {
    uploadMock.mockResolvedValue(failed([issue("SH-E101", { field: "（檔案）", line: 0, message: "檔案是空的" })], ""));
    const { editor, upload } = renderPage();
    setText(editor, "old text");

    await userEvent.upload(upload, new File([], "SKILL.md"));

    expect(await screen.findByText("SH-E101")).toBeInTheDocument();
    expect(editor.value).toBe("");
  });

  it("keeps the editor when the uploaded file is not UTF-8", async () => {
    uploadMock.mockResolvedValue(failed([issue("SH-E102")], null));
    const { editor, upload } = renderPage();
    setText(editor, "keep me");

    await userEvent.upload(upload, new File([new Uint8Array([0xa4, 0xa4])], "SKILL.md"));

    expect(await screen.findByText("SH-E102")).toBeInTheDocument();
    expect(editor.value).toBe("keep me");
  });

  it.each([
    ["SH-E202", 413, "內容超過 1 MB（1,048,576 bytes）上限", "縮短內容，或在本機用 skillhub validate 驗證"],
    ["SH-E203", 400, "只接受副檔名為 .md 的單一文字檔", "改上傳 SKILL.md"],
  ])("shows %s message and suggestion without a result", async (code, status, message, suggestion) => {
    textMock.mockResolvedValue({ kind: "apiError", status, error: { code, message, suggestion } });
    const { editor, button } = renderPage();
    setText(editor, VALID);

    await userEvent.click(button());

    expect(await screen.findByText(message)).toBeInTheDocument();
    expect(screen.getByText(new RegExp(suggestion))).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "驗證結果" })).toBeNull();
    expect(editor.value).toBe(VALID);
  });

  it("keeps content and re-enables the button after a 15-second timeout", async () => {
    vi.useFakeTimers();
    textMock.mockImplementation(
      () => new Promise((resolve) => setTimeout(() => resolve({ kind: "connectionError", reason: "timeout" }), 15_000)),
    );
    const { editor, button } = renderPage();
    setText(editor, VALID);

    fireEvent.click(button());
    expect(screen.getByRole("button", { name: "驗證中…" })).toBeDisabled();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(15_000);
    });

    expect(screen.getByText("驗證請求失敗，請稍後再試")).toBeInTheDocument();
    expect(editor.value).toBe(VALID);
    expect(button()).toBeEnabled();
  });

  it("handles a network failure the same way", async () => {
    textMock.mockResolvedValue({ kind: "connectionError", reason: "network" });
    const { editor, button } = renderPage();
    setText(editor, VALID);

    await userEvent.click(button());

    expect(await screen.findByText("驗證請求失敗，請稍後再試")).toBeInTheDocument();
    expect(editor.value).toBe(VALID);
  });
});
