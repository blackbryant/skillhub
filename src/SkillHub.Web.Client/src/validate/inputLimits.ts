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

export function isMarkdownFileName(name: string): boolean {
  return name.toLowerCase().endsWith(".md");
}
