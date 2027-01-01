import { build } from "esbuild";
import { writeFile, readFile, mkdir } from "node:fs/promises";
import { createHash } from "node:crypto";
import { basename } from "node:path";

const apps = ["Platform", "CoreApp", "Billing", "Medical", "Clinical"];
const targets = process.argv.slice(2);
const common = {
    format: "esm", target: "es2022", bundle: true, minify: true,
    entryNames: "[name]-[hash]", metafile: true
};
// A standalone build carries a local shell. Unified navigation only requests
// the remote module and template from each business host.
const shell = await build({
    ...common, entryPoints: ["Client/shell.ts", "Client/theme.css"],
    alias: {jquery: process.cwd() + "/node_modules/jquery/dist/jquery.js"}, splitting: true, chunkNames: "lib-[hash]",
    outdir: "dist", write: false
});
for (const app of targets.length ? targets : apps) {
    if (!apps.includes(app)) throw Error("Unknown target");
    const outdir = app + "/wwwroot/dist";
    await mkdir(outdir, {recursive: true});
    const assets = {host: app};
    for (const file of shell.outputFiles) {
        const name = basename(file.path);
        if (name.startsWith("shell-")) assets.module = "/dist/" + name;
        if (name.startsWith("theme-")) assets.css = "/dist/" + name;
        await writeFile(outdir + "/" + name, file.contents);
    }
    await writeFile(outdir + "/shell.json", JSON.stringify(assets));
    if (app === "Platform") continue;
    const result = await build({...common, entryPoints: [app + "/page.ts"], outdir});
    const html = await readFile(app + "/view.html");
    const hash = createHash("sha256").update(html).digest("hex").slice(0, 16);
    const manifest = {
        contract: "2", module: "/dist/" + basename(Object.keys(result.metafile.outputs)[0]),
        view: "/dist/view-" + hash + ".html"
    };
    await writeFile(app + "/wwwroot" + manifest.view, html);
    await writeFile(outdir + "/manifest.json", JSON.stringify(manifest));
}
