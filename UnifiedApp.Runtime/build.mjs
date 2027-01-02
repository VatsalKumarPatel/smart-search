import { createRequire } from "node:module";
import { build } from "esbuild";
import { writeFile, readdir, mkdir, readFile } from "node:fs/promises";
import { compile } from "sass";
import { basename } from "node:path";

const apps = ["Platform", "CoreApp", "Billing", "Medical", "Clinical"];
const targets = process.argv.slice(2);
const common = {
    format: "esm", target: "es2022", bundle: true, minify: true,
    entryNames: "[name]-[hash]", write: false, outdir: "dist"
};
const platform = JSON.stringify("http://localhost:5310");
const grid = await build({
    ...common, entryPoints: ["Client/grid.ts"], splitting:true, chunkNames:"chunk-[hash]",
    alias: {jquery: createRequire(import.meta.url).resolve("jquery")}
});
const controls = "/dist/" + basename(grid.outputFiles.find(f => /^grid-/.test(basename(f.path))).path);
const widget = await build({...common, stdin:{ contents:compile("Client/widgets.scss", {
    loadPaths:[createRequire(import.meta.url).resolve("@progress/kendo-theme-default/package.json").replace(/@progress.*/, "")],
    silenceDeprecations:["import","global-builtin","color-functions","if-function"]
}).css, loader:"css", sourcefile:"widgets.css"},entryNames:"widgets-[hash]"});
const widgetCss = "/dist/" + basename(widget.outputFiles[0].path);
const shell = await build({
    ...common, entryPoints: ["Client/shell.ts", "Client/theme.css"],
    loader: {".html": "text", ".cshtml": "text"},
    define: {GRID_ASSET: JSON.stringify(controls), WIDGET_CSS: JSON.stringify(widgetCss), PLATFORM_ORIGIN: platform}
});
const asset = suffix => "/dist/" + basename(shell.outputFiles.find(f => f.path.endsWith(suffix)).path);
const release = {contract: "1", module: asset(".js"), css: asset(".css")};
const bootstrap = await build({
    ...common, entryPoints: ["Client/bootstrap.ts"],
    define: {LOCAL_RELEASE: JSON.stringify(release), PLATFORM_ORIGIN: platform}
});
const worker = await build({...common, entryPoints:["Client/worker/worker.ts"],format:"iife"});
const readLayout = name => readFile("Client/layout/"+name+".html","utf8");
const initial = (await readLayout("layout"))
    .replace('<div data-header></div>',await readLayout("header"))
    .replace('<div data-navigation></div>',await readLayout("navbar"))
    .replace('<div data-sidebar></div>',await readLayout("right-sidebar"))
    .replace('<main tabindex="-1"></main>','<main tabindex="-1"><div class="skeleton" role="status">Loading workspace…</div></main>');
const critical = await readFile("Client/theme.css","utf8");
const entry = "/dist/" + basename(bootstrap.outputFiles[0].path);

// Compile common sources once. Local copies are cold-start insurance for each
// independent deployment. An online host resolves Platform's current release.
for (const app of targets.length ? targets : apps) {
    if (!apps.includes(app)) throw Error("Unknown target");
    const outdir = app + "/wwwroot/dist";
    await mkdir(outdir, {recursive: true});
    await writeFile(app + "/wwwroot/harbor-sw.js",worker.outputFiles[0].contents);
    const files = [...bootstrap.outputFiles, ...shell.outputFiles, ...grid.outputFiles, ...widget.outputFiles];
    await writeFile(outdir + "/initial.html",initial);
    await writeFile(outdir + "/critical.css",critical);
    let manifest;
    if (app !== "Platform") {
        const scripts = await readdir(app + "/Scripts").catch(error => {
            if (error.code !== "ENOENT") throw error;
            return [];
        });
        const modules = {};
        for (const file of scripts.filter(f => /^[A-Za-z][A-Za-z0-9]*\.ts$/.test(f))) {
            const key = basename(file, ".ts").toLowerCase();
            const result = await build({...common, entryPoints:[app + "/Scripts/" + file],
                entryNames:"page-[name]-[hash]"});
            files.push(...result.outputFiles);
            modules[key] = "/dist/" + basename(result.outputFiles[0].path);
        }
        manifest = { contract:"6", controls, widgetCss, modules };
    }
    for (const file of files) await writeFile(outdir + "/" + basename(file.path), file.contents);
    if (manifest) await writeFile(outdir + "/manifest.json", JSON.stringify(manifest));
    await writeFile(outdir + "/shell.json", JSON.stringify({...release, host: app, bootstrap: entry}));
}
