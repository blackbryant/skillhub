// 線上驗證的前端檢查（FR-005、contracts/ui-pages.md「3. 線上驗證」）；後端仍會再檢查一次
export const MAX_CONTENT_BYTES = 1_048_576;

const encoder = new TextEncoder();

export function utf8ByteLength(text: string): number {
  return encoder.encode(text).length;
}

export function exceedsLimit(text: string): boolean {
  return utf8ByteLength(text) > MAX_CONTENT_BYTES;
}

export function isBlank(text: string): boolean {
  return text.trim() === "";
}

/** 編輯區下方的大小顯示（只是提示；上限判斷仍用 exceedsLimit）。 */
export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < MAX_CONTENT_BYTES) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / MAX_CONTENT_BYTES).toFixed(2)} MB`;
}

export function isMarkdownFileName(name: string): boolean {
  return name.toLowerCase().endsWith(".md");
}
