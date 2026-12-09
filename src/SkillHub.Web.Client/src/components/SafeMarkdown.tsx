import Markdown, { defaultUrlTransform, type Components } from "react-markdown";

// contracts/ui-pages.md「安全呈現」：不渲染原始 HTML（以文字顯示）；只有 http、https、mailto 是可點的連結
const WEB_LINK = /^(https?:|mailto:)/i;
const WEB_IMAGE = /^https?:/i;

interface MdNode {
  type: string;
  value?: string;
  children?: MdNode[];
}

/** 把 Markdown 中的原始 HTML 節點改成一般文字，讓 <script> 等以文字顯示，而不是被丟掉或執行。 */
function remarkHtmlAsText() {
  const walk = (node: MdNode) => {
    if (node.type === "html") node.type = "text";
    node.children?.forEach(walk);
  };
  return (tree: MdNode) => walk(tree);
}

const components: Components = {
  a: ({ href, children }) =>
    href && WEB_LINK.test(href) ? (
      <a href={href} target="_blank" rel="noopener noreferrer">
        {children}
      </a>
    ) : (
      <span className="link-text">{children}</span>
    ),
  img: ({ src, alt }) =>
    typeof src === "string" && WEB_IMAGE.test(src) ? <img src={src} alt={alt ?? ""} /> : <span className="image-alt">{alt}</span>,
};

// 頁面已有自己的 <h1>（FR-018：每頁只有一個 h1），Markdown 內的標題一律降一級
const demoted: Components = {
  ...components,
  h1: ({ children }) => <h2>{children}</h2>,
  h2: ({ children }) => <h3>{children}</h3>,
  h3: ({ children }) => <h4>{children}</h4>,
  h4: ({ children }) => <h5>{children}</h5>,
  h5: ({ children }) => <h6>{children}</h6>,
};

export function SafeMarkdown({ markdown, demoteHeadings = false }: { markdown: string; demoteHeadings?: boolean }) {
  return (
    <div className="markdown">
      <Markdown remarkPlugins={[remarkHtmlAsText]} urlTransform={defaultUrlTransform} components={demoteHeadings ? demoted : components}>
        {markdown}
      </Markdown>
    </div>
  );
}
