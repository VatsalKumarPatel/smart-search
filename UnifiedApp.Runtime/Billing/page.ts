import type { Platform } from "../Client/contracts";

export function createPage(platform: Platform) {
    return platform.createGrid({
    "title": "Invoices",
    "single": "invoice",
    "name": "Invoice number",
    "detail": "Amount (₹)",
    "statuses": [
        "Pending",
        "Paid",
        "Overdue"
    ]
});
}
