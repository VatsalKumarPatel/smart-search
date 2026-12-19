import { asItems, getField, visibleIn, compareValues, sortKey } from '../model.js';
import { fieldNode, titleNode, badgesNode } from './shared.js';

function deriveColumns(items) {
    const first = items[0];
    return (first?.fields || [])
        .filter((f) => visibleIn(f, 'list'))
        .map((f) => ({ key: f.key, label: f.label, type: f.type, sortable: true }));
}

export const listView = {
    id: 'list',
    label: 'Table',
    canRender: (section) => asItems(section).length > 0,

    render(section, ctx) {
        const { h } = ctx;
        const items = [...asItems(section)];
        const columns = section.columns && section.columns.length ? section.columns : deriveColumns(items);
        const hasActions = items.some((i) => (i.secondaryLinks || []).length > 0);
        let sort = null; // { key, dir }

        const tbody = h('tbody');
        const headRow = h('tr');
        const table = h('table', { class: 'ssr-table' },
            section.sectionTitle ? h('caption', { class: 'ssr-visually-hidden', text: section.sectionTitle }) : null,
            h('thead', null, headRow), tbody);

        const headers = [];
        const addHeader = (key, label, sortable) => {
            const th = h('th', { attrs: { scope: 'col' } });
            if (sortable) {
                const btn = h('button', {
                    class: 'ssr-sort', text: label, attrs: { type: 'button' },
                    on: { click: () => { sort = { key, dir: sort?.key === key && sort.dir === 'asc' ? 'desc' : 'asc' }; draw(); } },
                });
                th.appendChild(btn);
            } else {
                th.textContent = label;
            }
            headers.push({ key, th });
            headRow.appendChild(th);
        };

        addHeader('__title', ctx.t('name'), true);
        columns.forEach((c) => addHeader(c.key, c.label, c.sortable !== false));
        if (hasActions) addHeader('__actions', ctx.t('actions'), false);

        function valueFor(item, key) {
            if (key === '__title') return item.title;
            return sortKey(getField(item, key));
        }

        function draw() {
            let rows = items;
            if (sort) {
                const dir = sort.dir === 'asc' ? 1 : -1;
                rows = [...items].sort((a, b) => dir * compareValues(valueFor(a, sort.key), valueFor(b, sort.key)));
            }
            headers.forEach(({ key, th }) => {
                if (key === '__actions') return;
                if (sort && sort.key === key) th.setAttribute('aria-sort', sort.dir === 'asc' ? 'ascending' : 'descending');
                else th.removeAttribute('aria-sort');
            });
            tbody.textContent = '';
            for (const item of rows) {
                const tr = h('tr');
                tr.appendChild(h('td', { class: 'ssr-cell-title' },
                    titleNode(ctx, item),
                    item.subtitle ? h('div', { class: 'ssr-muted ssr-small', text: item.subtitle }) : null,
                    badgesNode(ctx, item.badges)));
                for (const c of columns) {
                    const f = getField(item, c.key);
                    const numeric = String(c.type || f?.type || '').toLowerCase() === 'number';
                    tr.appendChild(h('td', { class: numeric ? 'ssr-cell-num' : '' }, fieldNode(ctx, f)));
                }
                if (hasActions) {
                    tr.appendChild(h('td', { class: 'ssr-cell-actions' },
                        (item.secondaryLinks || []).map((l) => ctx.link(l, l.label, item))));
                }
                tbody.appendChild(tr);
            }
        }
        draw();
        return h('div', { class: 'ssr-table-wrap' }, table);
    },
};
