import type { Platform } from "../Client/contracts";

export function createPage(platform: Platform) {
    return platform.createGrid({
    "title": "Visits",
    "single": "visit",
    "name": "Visit reference",
    "detail": "Department",
    "statuses": [
        "Scheduled",
        "Completed",
        "Cancelled"
    ]
});
}
