// Small DOM helpers. Nothing here ever uses innerHTML: every piece of server data goes in
// through textContent / setAttribute, so a value like "<img onerror=...>" is shown as text.

export function createDom(doc) {
    /** h('div', { class: 'x', attrs: { 'aria-label': 'y' }, on: { click } }, child, 'text', ...) */
    function h(tag, props, ...children) {
        const node = doc.createElement(tag);
        if (props) {
            if (props.class) node.className = props.class;
            if (props.text != null) node.textContent = String(props.text);
            if (props.attrs) {
                for (const [k, v] of Object.entries(props.attrs)) {
                    if (v != null && v !== false) node.setAttribute(k, v === true ? '' : String(v));
                }
            }
            if (props.on) {
                for (const [evt, fn] of Object.entries(props.on)) node.addEventListener(evt, fn);
            }
        }
        append(node, children);
        return node;
    }

    function append(node, children) {
        for (const c of children.flat()) {
            if (c == null || c === false) continue;
            node.appendChild(typeof c === 'string' || typeof c === 'number' ? doc.createTextNode(String(c)) : c);
        }
    }

    function svg(tag, attrs, ...children) {
        const node = doc.createElementNS('http://www.w3.org/2000/svg', tag);
        if (attrs) for (const [k, v] of Object.entries(attrs)) if (v != null) node.setAttribute(k, String(v));
        append(node, children);
        return node;
    }

    return { h, svg };
}

/**
 * Only same-site links are allowed. The server builds every URL (permission-checked),
 * but the library still refuses javascript:, data:, protocol-relative and cross-origin URLs.
 * Returns the URL to use, or null when it is not allowed.
 */
export function safeUrl(url, origin) {
    if (typeof url !== 'string') return null;
    const u = url.trim();
    if (!u) return null;
    // "//host", "/\host" and "\\host" are treated as protocol-relative by browsers
    if (/^[\\/]{2}/.test(u) || /^\/\\/.test(u)) return null;
    if (u.startsWith('/')) return u;
    if (u.startsWith('?') || u.startsWith('#')) return u;
    try {
        const parsed = new URL(u);
        if ((parsed.protocol === 'http:' || parsed.protocol === 'https:') && origin && parsed.origin === origin) {
            return parsed.href;
        }
    } catch { /* not an absolute URL */ }
    return null;
}
