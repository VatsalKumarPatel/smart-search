import type { Platform } from "../Client/contracts";

export function createPage(platform: Platform) {
    return platform.createGrid({
    "title": "Team",
    "single": "team member",
    "name": "Full name",
    "detail": "Role",
    "statuses": [
        "On duty",
        "Off duty",
        "On leave"
    ]
});
}
