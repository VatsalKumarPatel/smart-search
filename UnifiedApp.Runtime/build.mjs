import { build } from "esbuild";
import { writeFile, readFile } from "node:fs/promises";
import { createHash } from "node:crypto";
import { basename } from "node:path";

const apps = ["Platform", "CoreApp", "Billing", "Medical", "Clinical"];
const targets = process.argv.slice(2);
for (const app of targets.length ? targets : apps) {
    if (!apps.includes(app)) throw Error("Unknown target");
    const shell = app === "Platform";
    const outdir = app + "/wwwroot/dist";
    const result = await build({
        entryPoints: shell ? ["Client/shell.ts", "Client/theme.css"] : [app + "/page.ts"],
        format: "esm", target: "es2022", bundle: true, minify: true,
        outdir, entryNames: "[name]-[hash]", metafile: true
    });
    const manifest = { contract: "1" };
    for (const path of Object.keys(result.metafile.outputs)) {
        manifest[path.endsWith(".css") ? "css" : "module"] = "/dist/" + basename(path);
    }
    if (!shell) {
        const html = await readFile(app + "/view.html");
        const hash = createHash("sha256").update(html).digest("hex").slice(0, 16);
        manifest.view = "/dist/view-" + hash + ".html";
        await writeFile(app + "/wwwroot" + manifest.view, html);
    }
    await writeFile(outdir + "/manifest.json", JSON.stringify(manifest));
}
