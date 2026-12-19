const f = (key, label, value, type = 'Text', extra = {}) => ({ key, label, value, type, ...extra });

export const visits = {
    queryId: '11111111-1111-1111-1111-111111111111', query: 'last visits for vatsal',
    interpretedAs: 'Last visits for clients matching "vatsal"',
    layout: 'List', availableLayouts: ['List', 'Cards', 'Timeline'],
    columns: [
        { key: 'date', label: 'Date', type: 'Date', sortable: true },
        { key: 'amount', label: 'Billed', type: 'Number', sortable: true },
    ],
    items: [
        { entityType: 'Visit', entityId: 1, title: 'Vatsal Patel', subtitle: 'MRN 100245', initials: 'VP',
          fields: [f('date', 'Date', '02-Nov-2026', 'Date', { sortValue: '2026-11-02' }), f('amount', 'Billed', '1,200', 'Number'), f('prov', 'Provider', 'Dr. Shah', 'Person', { showIn: 'Panel, Cards' })],
          badges: [{ text: 'Completed', tone: 'Success' }],
          primaryLink: { key: 'VisitDetail', label: 'Open visit', url: '/visits/1?src=smartsearch' },
          secondaryLinks: [{ key: 'ClientChart', label: 'Chart', url: '/clients/42' }] },
        { entityType: 'Visit', entityId: 2, title: 'Vatsal Patel', subtitle: 'MRN 100245', initials: 'VP',
          fields: [f('date', 'Date', '10-Jan-2026', 'Date', { sortValue: '2026-01-10' }), f('amount', 'Billed', '300', 'Number')],
          badges: [], primaryLink: { key: 'VisitDetail', label: 'Open visit', url: '/visits/2' } },
        { entityType: 'Visit', entityId: 3, title: 'Vatsal Patel', fields: [f('date', 'Date', '05-Jun-2026', 'Date', { sortValue: '2026-06-05' }), f('amount', 'Billed', '950', 'Number')],
          primaryLink: { key: 'VisitDetail', label: 'Open visit', url: '/visits/3' } },
    ],
    totalCount: 3, hasMore: false,
};

export const billingChart = {
    layout: 'Chart', availableLayouts: ['Chart', 'List'], sectionTitle: 'Billing by month',
    chart: { kind: 'Bar', title: 'Billed by month', labels: ['Oct', 'Nov', 'Dec'], valueFormat: 'currency',
             series: [{ name: 'Billed', values: [1200, 950, 1800] }] },
    columns: [{ key: 'amount', label: 'Billed', type: 'Number', sortable: true }],
    items: [
        { entityType: 'Month', entityId: 1, title: 'Oct', fields: [f('amount', 'Billed', '$1,200', 'Number')] },
        { entityType: 'Month', entityId: 2, title: 'Nov', fields: [f('amount', 'Billed', '$950', 'Number')] },
        { entityType: 'Month', entityId: 3, title: 'Dec', fields: [f('amount', 'Billed', '$1,800', 'Number')] },
    ],
    totalCount: 3,
};

export const multi = {
    queryId: '22222222-2222-2222-2222-222222222222', query: 'last medication and billing',
    interpretedAs: 'Two parts', layout: 'List',
    sections: [
        { sectionTitle: 'Last medication', layout: 'Panel', availableLayouts: ['Panel', 'List'],
          items: [{ entityType: 'Medication', entityId: 9, title: 'Sertraline 50 mg', subtitle: 'Vatsal Patel',
                    fields: [f('status', 'Status', 'Active', 'Badge')], primaryLink: { key: 'Med', label: 'Open', url: '/med/9' } }], totalCount: 1 },
        billingChart,
        { sectionTitle: 'Billing', layout: 'List', message: { kind: 'Warning', text: "You don't have access to this information." } },
    ],
};

export const tooBroad = {
    queryId: '33333333-3333-3333-3333-333333333333', query: 'transactions for john', layout: 'Empty',
    refine: {
        message: 'I found 12 matching client records, which is more than the 5 I can look up at once. Please use a more precise search, for example the full name or MRN, and try again.',
        totalMatches: 12,
        options: [
            { label: 'John Smith', detail: 'MRN 100245', prompt: 'transactions for John Smith, MRN 100245', pick: 'c|clientId|1', rerunUrl: '/smart-search/results?pick=c%7CclientId%7C1' },
            { label: 'John Shah', detail: 'MRN 100300', prompt: 'transactions for John Shah, MRN 100300', pick: null, rerunUrl: null },
        ],
    },
};
