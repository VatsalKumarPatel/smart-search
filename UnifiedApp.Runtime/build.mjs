import { build } from "esbuild";
import { writeFile, readFile, mkdir } from "node:fs/promises";
import { basename } from "node:path";

const apps = ["Platform", "CoreApp", "Billing", "Medical", "Clinical"];
const targets = process.argv.slice(2);
const common = {
    format: "esm", target: "es2022", bundle: true, minify: true,
    entryNames: "[name]-[hash]", metafile: true
};
// Produce one byte-identical controls bundle for every host. Inject its
// fingerprint into the shell so the first app can supply the shared runtime.
const grid = await build({
    ...common, entryPoints: ["Client/grid.ts"], outdir: "dist", write: false,
    alias: {jquery: process.cwd() + "/node_modules/jquery/dist/jquery.js"}
});
const controls = "/dist/" + basename(grid.outputFiles[0].path);
const shell = await build({
    ...common, entryPoints: ["Client/shell.ts", "Client/theme.css"],
    loader: {".html": "text"}, define: {GRID_ASSET: JSON.stringify(controls)},
    outdir: "dist", write: false
});
for (const app of targets.length ? targets : apps) {
    if (!apps.includes(app)) throw Error("Unknown target");
    const outdir = app + "/wwwroot/dist";
    await mkdir(outdir, {recursive: true});
    const assets = {host: app};
    for (const file of [...shell.outputFiles, ...grid.outputFiles]) {
        const name = basename(file.path);
        if (name.startsWith("shell-")) assets.module = "/dist/" + name;
        if (name.startsWith("theme-")) assets.css = "/dist/" + name;
        await writeFile(outdir + "/" + name, file.contents);
    }
    await writeFile(outdir + "/shell.json", JSON.stringify(assets));
    if (app === "Platform") continue;
    const result = await build({...common, entryPoints: [app + "/page.ts"], outdir});
    const pages = JSON.parse(await readFile(app + "/pages.json", "utf8"));
    const manifest = {
        contract: "4", controls, module: "/dist/" + basename(Object.keys(result.metafile.outputs)[0]),
        views: Object.fromEntries(pages.map(({key}) => [key, "/views/" + key]))
    };
    await writeFile(outdir + "/manifest.json", JSON.stringify(manifest));
}
