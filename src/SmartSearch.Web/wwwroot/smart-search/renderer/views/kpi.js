import { asItems, fieldType } from '../model.js';

const numberField = (item) => (item.fields || []).find((f) => fieldType(f) === 'number');

export const kpiView = {
    id: 'kpi',
    label: 'Summary',
    canRender: (section) => {
        const items = asItems(section);
        return items.length > 0 && items.length <= 8 && items.every((i) => numberField(i));
    },

    render(section, ctx) {
        const { h } = ctx;
        return h('div', { class: 'ssr-kpis' }, asItems(section).map((item) => {
            const f = numberField(item);
            return h('div', { class: 'ssr-kpi' },
                h('div', { class: 'ssr-kpi__value', text: f.value ?? '\u2014' }),
                h('div', { class: 'ssr-kpi__label' }, item.primaryLink ? ctx.link(item.primaryLink, item.title, item) : item.title),
                item.subtitle || f.label ? h('div', { class: 'ssr-muted ssr-small', text: item.subtitle || f.label }) : null);
        }));
    },
};
