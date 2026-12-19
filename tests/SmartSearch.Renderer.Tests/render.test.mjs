import { test } from 'node:test';
import assert from 'node:assert/strict';
import { JSDOM } from 'jsdom';
import { visits, billingChart, multi, tooBroad } from './fixtures.mjs';
import { createRenderer, safeUrl } from '../../src/SmartSearch.Web/wwwroot/smart-search/renderer/index.js';

function setup(options = {}) {
    const dom = new JSDOM('<!doctype html><div id="out"></div>', { url: 'https://ehr.example.com/' });
    const out = dom.window.document.getElementById('out');
    const r = createRenderer(out, { origin: 'https://ehr.example.com', ...options });
    return { r, out, window: dom.window };
}
const q = (out, sel) => [...out.querySelectorAll(sel)];

test('List layout renders a table with links and header', () => {
    const { r, out } = setup();
    r.render(visits);
    assert.equal(q(out, 'table.ssr-table').length, 1);
    assert.equal(q(out, 'tbody tr').length, 3);
    assert.equal(q(out, '.ssr-interpreted')[0].textContent, 'Last visits for clients matching "vatsal"');
    const a = q(out, 'tbody tr:first-child a[data-ssr-link="VisitDetail"]')[0];
    assert.equal(a.getAttribute('href'), '/visits/1?src=smartsearch');
    assert.ok(q(out, 'th').some((th) => th.textContent === 'Actions'));      // secondary links column
});

test('sorting by a date column uses sortValue, toggles direction, sets aria-sort', () => {
    const { r, out } = setup();
    r.render(visits);
    const btn = q(out, 'th button').find((b) => b.textContent === 'Date');
    const dates = () => q(out, 'tbody tr').map((tr) => tr.children[1].textContent);
    btn.click();
    assert.deepEqual(dates(), ['10-Jan-2026', '05-Jun-2026', '02-Nov-2026']);
    assert.equal(btn.closest('th').getAttribute('aria-sort'), 'ascending');
    btn.click();
    assert.deepEqual(dates(), ['02-Nov-2026', '05-Jun-2026', '10-Jan-2026']);
    assert.equal(btn.closest('th').getAttribute('aria-sort'), 'descending');
});

test('numeric columns sort as numbers, not text', () => {
    const { r, out } = setup();
    r.render(visits);
    q(out, 'th button').find((b) => b.textContent === 'Billed').click();
    assert.deepEqual(q(out, 'tbody tr').map((tr) => tr.children[2].textContent), ['300', '950', '1,200']);
});

test('toggle switches layout locally and respects showIn', () => {
    const { r, out } = setup();
    const seen = [];
    r.on('layoutchange', (e) => seen.push(e.layout));
    r.render(visits);
    const btns = q(out, '.ssr-toggle__btn');
    assert.deepEqual(btns.map((b) => b.textContent), ['Table', 'Cards', 'Timeline']);
    btns[1].click();
    assert.equal(q(out, '.ssr-card').length, 3);
    assert.ok(q(out, '.ssr-card')[0].textContent.includes('Dr. Shah'));        // showIn includes Cards
    assert.equal(q(out, '.ssr-toggle__btn[aria-pressed="true"]')[0].textContent, 'Cards');
    q(out, '.ssr-toggle__btn')[2].click();
    assert.equal(q(out, '.ssr-timeline__item').length, 3);
    assert.equal(q(out, '.ssr-timeline__time')[0].textContent, '02-Nov-2026');    // newest first
    assert.deepEqual(seen, ['cards', 'timeline']);
});

test('layoutChange "server" only raises the event', () => {
    const { r, out } = setup({ layoutChange: 'server' });
    let evt;
    r.on('layoutchange', (e) => { evt = e; });
    r.render(visits);
    q(out, '.ssr-toggle__btn')[1].click();
    assert.equal(evt.layout, 'cards');
    assert.equal(q(out, '.ssr-card').length, 0);
});

test('server data is never interpreted as HTML', () => {
    const { r, out } = setup();
    const evil = structuredClone(visits);
    evil.items[0].title = '<img src=x onerror=alert(1)>';
    evil.interpretedAs = '<script>alert(1)</script>';
    r.render(evil);
    assert.equal(q(out, 'img, script').length, 0);
    assert.ok(out.textContent.includes('<img src=x onerror=alert(1)>'));
});

test('unsafe link URLs are shown as text, not anchors', () => {
    assert.equal(safeUrl('javascript:alert(1)', 'https://a.com'), null);
    assert.equal(safeUrl('//evil.com/x', 'https://a.com'), null);
    assert.equal(safeUrl('/\\evil.com', 'https://a.com'), null);
    assert.equal(safeUrl('https://evil.com/x', 'https://a.com'), null);
    assert.equal(safeUrl('data:text/html,x', 'https://a.com'), null);
    assert.equal(safeUrl('/clients/1', 'https://a.com'), '/clients/1');
    assert.equal(safeUrl('https://a.com/x', 'https://a.com'), 'https://a.com/x');
    const { r, out } = setup();
    const bad = structuredClone(visits);
    bad.items[0].primaryLink.url = 'javascript:alert(1)';
    r.render(bad);
    assert.equal(q(out, 'a[href^="javascript"]').length, 0);
    assert.ok(out.textContent.includes('Vatsal Patel'));
});

test('linkclick event carries the link and item', () => {
    const { r, out } = setup();
    let got;
    r.on('linkclick', (e) => { got = e; });
    r.render(visits);
    q(out, 'a[data-ssr-link="VisitDetail"]')[0].click();
    assert.equal(got.link.key, 'VisitDetail');
    assert.equal(got.item.entityId, 1);
});

test('chart layout draws SVG bars with an accessible data table and formatted ticks', () => {
    const { r, out } = setup();
    r.render(billingChart);
    assert.equal(q(out, 'svg.ssr-chart__svg rect.ssr-chart__bar').length, 3);
    assert.equal(q(out, 'svg')[0].getAttribute('aria-label'), 'Billed by month');
    assert.ok(q(out, 'table.ssr-visually-hidden td').some((td) => td.textContent === '$1,800'));
    assert.ok(q(out, 'svg title').some((t) => t.textContent === 'Dec \u2014 Billed: $1,800'));
    assert.deepEqual(q(out, '.ssr-toggle__btn').map((b) => b.textContent), ['Chart', 'Table']);
});

test('line chart and custom chartRenderer hook', () => {
    const line = structuredClone(billingChart);
    line.chart.kind = 'Line';
    const a = setup(); a.r.render(line);
    assert.equal(q(a.out, 'polyline').length, 1);
    assert.equal(q(a.out, 'circle').length, 3);

    const calls = []; let cleaned = 0;
    const pie = structuredClone(billingChart); pie.chart.kind = 'Pie';
    const b = setup({ chartRenderer: (spec, host) => { calls.push(spec.kind); return () => { cleaned++; }; } });
    b.r.render(pie);
    assert.deepEqual(calls, ['Pie']);
    b.r.destroy();
    assert.equal(cleaned, 1);

    const c = setup(); c.r.render(pie);                                   // pie without a plugged-in renderer falls back to table
    assert.equal(q(c.out, 'svg').length, 0);
    assert.equal(q(c.out, 'table.ssr-table').length, 1);
});

test('multi-part response renders one section per part, each with its own layout and message', () => {
    const { r, out } = setup();
    r.render(multi);
    const sections = q(out, 'section.ssr-section');
    assert.equal(sections.length, 3);
    assert.deepEqual(q(out, '.ssr-section__title').map((x) => x.textContent), ['Last medication', 'Billing by month', 'Billing']);
    assert.equal(sections[0].querySelectorAll('.ssr-panel').length, 1);
    assert.equal(sections[1].querySelectorAll('svg').length, 1);
    assert.ok(sections[2].querySelector('.ssr-message--warning').textContent.includes("don't have access"));
});

test('layout the data cannot support falls back instead of breaking', () => {
    const { r, out } = setup();
    const noDates = structuredClone(visits);
    noDates.layout = 'Timeline';
    noDates.items.forEach((i) => { i.fields = i.fields.filter((x) => x.type !== 'Date'); });
    r.render(noDates);
    assert.equal(q(out, '.ssr-timeline').length, 0);
    assert.equal(q(out, 'table.ssr-table').length, 1);
});

test('empty, error message, paging, follow-ups and did-you-mean', () => {
    const { r, out } = setup();
    r.render({ layout: 'Empty', items: [] });
    assert.ok(out.textContent.includes('No results found.'));

    r.render({ message: { kind: 'Error', text: 'Search failed' } });
    assert.equal(q(out, '[role="alert"]')[0].textContent, 'Search failed');

    const events = [];
    r.on('page', (e) => events.push(['page', e.page]));
    r.on('followup', (e) => events.push(['followup', e.followUp.text]));
    r.on('suggestion', (e) => events.push(['suggestion', e.suggestion.clientId]));
    r.render({ ...visits, paging: { page: 2, pageSize: 10, totalPages: 3 }, followUps: [{ text: 'Show all visits', url: '/x' }],
        nameResolution: { status: 'Suggest', input: 'vatsl', suggestions: [{ clientId: 42, displayName: 'Vatsal Patel', detail: 'MRN 1', score: 0.9, rerunUrl: '/r' }] } });
    q(out, '.ssr-paging .ssr-btn')[1].click();
    q(out, '.ssr-chip')[0].click();
    q(out, '.ssr-dym .ssr-btn')[0].click();
    assert.deepEqual(events, [['page', 3], ['followup', 'Show all visits'], ['suggestion', 42]]);
});

test('"showing N of M" and custom views', () => {
    const { r, out } = setup({ views: [{ id: 'compact', label: 'Compact', canRender: () => true,
        render: (s, ctx) => ctx.h('p', { class: 'x-compact', text: `${s.items.length} rows` }) }] });
    r.render({ ...visits, totalCount: 140, hasMore: true, layout: 'Compact', availableLayouts: ['Compact', 'List'] });
    assert.equal(q(out, '.x-compact')[0].textContent, '3 rows');
    assert.ok(out.textContent.includes('Showing 3 of 140+'));
});

test('too many matches: message plus options, and choosing one raises "refine" with the option', () => {
    const { r, out } = setup();
    const picked = [];
    r.on('refine', (e) => picked.push(e.option));
    r.render(tooBroad);
    assert.ok(q(out, '.ssr-refine__message')[0].textContent.includes('12 matching client records'));
    const buttons = q(out, '.ssr-refine__option');
    assert.equal(buttons.length, 2);
    assert.equal(buttons[0].querySelector('.ssr-refine__label').textContent, 'John Smith');
    assert.equal(buttons[0].querySelector('.ssr-refine__detail').textContent, 'MRN 100245');
    assert.ok(out.textContent.includes('Choose one to continue (Showing 2 of 12)'));
    buttons[0].click();
    buttons[1].click();
    assert.equal(picked[0].pick, 'c|clientId|1');
    assert.equal(picked[1].prompt, 'transactions for John Shah, MRN 100300');   // no pick: host runs the prompt as a new search
    assert.equal(q(out, 'table, .ssr-empty').length, 0);                          // no results view, no "No results found"
});

test('refine wins over message, works inside a section, and shows only the message when there are no options', () => {
    const { r, out } = setup();
    r.render({ ...tooBroad, message: { kind: 'Error', text: 'should not show' } });
    assert.equal(q(out, '[role="alert"]').length, 0);
    assert.equal(q(out, '.ssr-refine').length, 1);

    r.render({ queryId: 'x', layout: 'List', sections: [
        { sectionTitle: 'Transactions', layout: 'Empty', refine: { ...tooBroad.refine, options: [] } },
        { sectionTitle: 'Visits', ...visits },
    ] });
    assert.equal(q(out, '.ssr-section').length, 2);
    assert.equal(q(out, '.ssr-refine__option').length, 0);
    assert.ok(q(out, '.ssr-section')[0].textContent.includes('more than the 5'));
    assert.equal(q(out, '.ssr-section')[1].querySelectorAll('table').length, 1);      // other sections still render
});

test('refine text from the server is never interpreted as HTML', () => {
    const { r, out } = setup();
    const evil = structuredClone(tooBroad);
    evil.refine.options[0].label = '<img src=x onerror=alert(1)>';
    r.render(evil);
    assert.equal(q(out, 'img').length, 0);
    assert.ok(out.textContent.includes('<img src=x onerror=alert(1)>'));
});
