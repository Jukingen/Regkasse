/** Static web document fields for the POS shell. German UI, so the document language is de. */
export const POS_WEB_DOCUMENT = {
  title: 'Regkasse POS',
  description: 'Regkasse Kassensystem für den Verkauf an der Kasse.',
  lang: 'de',
} as const;

type WebDocumentTarget = {
  title: string;
  documentElement: { lang: string };
  head: { appendChild: (node: unknown) => void };
  querySelector: (selector: string) => { setAttribute: (name: string, value: string) => void } | null;
  createElement: (tag: string) => { setAttribute: (name: string, value: string) => void };
};

function resolveWebDocument(): WebDocumentTarget | undefined {
  if (typeof document === 'undefined') return undefined;
  return document as unknown as WebDocumentTarget;
}

/** Sets title, language, and meta description. No-ops when the web document is missing (native). */
export function applyPosWebDocument(doc: WebDocumentTarget | undefined = resolveWebDocument()): void {
  if (!doc) return;
  doc.title = POS_WEB_DOCUMENT.title;
  doc.documentElement.lang = POS_WEB_DOCUMENT.lang;
  let meta = doc.querySelector('meta[name="description"]');
  if (!meta) {
    meta = doc.createElement('meta');
    meta.setAttribute('name', 'description');
    doc.head.appendChild(meta);
  }
  meta.setAttribute('content', POS_WEB_DOCUMENT.description);
}
