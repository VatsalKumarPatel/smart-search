import type { GridOptions, Platform } from "./contracts";

// esbuild injects only the selected business application's pages.json.
declare const PAGE_DEFINITIONS: GridOptions[];

export function createPage(platform: Platform, key: string) {
    const options = PAGE_DEFINITIONS.find(page => page.key === key);
    if (!options) throw Error("Unknown page");
    return platform.createGrid(options);
}
