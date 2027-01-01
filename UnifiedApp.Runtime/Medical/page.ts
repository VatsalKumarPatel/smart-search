import type { Platform } from "../Client/contracts";

export function createPage(platform: Platform) {
    return platform.createGrid({
    "title": "Records",
    "single": "record",
    "name": "Record reference",
    "detail": "Document type",
    "statuses": [
        "In review",
        "Filed",
        "Draft"
    ]
});
}
