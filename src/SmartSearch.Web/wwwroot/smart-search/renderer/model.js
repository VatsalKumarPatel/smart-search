// Helpers that understand the SmartSearchResponse JSON the server sends
// (System.Text.Json, camelCase, enums as strings via JsonStringEnumConverter).

export const norm = (v) => (typeof v === 'string' ? v.trim().toLowerCase() : '');

/** "Cards" | "cards" | "table" -> canonical lower-case layout id. "table" is an alias of "list". */
export function layoutId(v) {
    const n = norm(v);
    return n === 'table' ? 'list' : n;
}

const FLAGS = { panel: 1, cards: 2, list: 4, all: 7 };

/**
 * ResultField.showIn is a [Flags] enum. With the string enum converter it arrives as
 * "All", "Panel", or "Panel, Cards"; as a number if the converter is not used.
 */
export function visibleIn(field, layout) {
    const s = field?.showIn;
    if (s == null) return true;
    const bit = FLAGS[layoutId(layout)];
    if (!bit) return true;                       // layouts without a flag (timeline, kpi...) show every field
    if (typeof s === 'number') return (s & bit) !== 0;
    const parts = String(s).split(',').map(norm);
    return parts.includes('all') || parts.includes(norm(layout));
}

export const fieldType = (f) => norm(f?.type);

export function getField(item, key) {
    return (item.fields || []).find((f) => f.key === key);
}

export const asItems = (section) => (Array.isArray(section.items) ? section.items : []);

/** Compare two display values: numbers numerically, dates by ISO sortValue, everything else as text. */
export function compareValues(a, b) {
    const x = a ?? '';
    const y = b ?? '';
    const nx = Number(String(x).replace(/[,$\s]/g, ''));
    const ny = Number(String(y).replace(/[,$\s]/g, ''));
    if (x !== '' && y !== '' && Number.isFinite(nx) && Number.isFinite(ny)) return nx - ny;
    return String(x).localeCompare(String(y), undefined, { numeric: true, sensitivity: 'base' });
}

export function sortKey(field) {
    return field?.sortValue ?? field?.value ?? '';
}

export const toneClass = (tone) => {
    const t = norm(tone);
    return ['info', 'success', 'warning', 'danger'].includes(t) ? t : 'neutral';
};
