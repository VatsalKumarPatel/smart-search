import type { Platform } from "../Client/contracts";
import pages from "./pages.json";

export function createPage(platform: Platform, key: string) {
    const options = pages.find(page => page.key === key);
    if (!options) throw Error("Unknown page");
    return platform.createGrid(options);
}
