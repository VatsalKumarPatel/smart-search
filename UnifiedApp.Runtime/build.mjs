import { createRequire } from "node:module";
import { build } from "esbuild";
import { writeFile, readFile, mkdir } from "node:fs/promises";
import { basename } from "node:path";

const apps = ["Platform", "CoreApp", "Billing", "Medical", "Clinical"];
const targets = process.argv.slice(2);
const common = {
    format: "esm", target: "es2022", bundle: true, minify: true,
    entryNames: "[name]-[hash]", write: false, outdir: "dist"
};
const platform = JSON.stringify("http://localhost:5310");
const grid = await build({
    ...common, entryPoints: ["Client/grid.ts"],
    alias: {jquery: createRequire(import.meta.url).resolve("jquery")}
});
const controls = "/dist/" + basename(grid.outputFiles[0].path);
const shell = await build({
    ...common, entryPoints: ["Client/shell.ts", "Client/theme.css"],
    loader: {".html": "text", ".cshtml": "text"},
    define: {GRID_ASSET: JSON.stringify(controls), PLATFORM_ORIGIN: platform}
});
const asset = suffix => "/dist/" + basename(shell.outputFiles.find(f => f.path.endsWith(suffix)).path);
const release = {contract: "1", module: asset(".js"), css: asset(".css")};
const bootstrap = await build({
    ...common, entryPoints: ["Client/bootstrap.ts"],
    define: {LOCAL_RELEASE: JSON.stringify(release), PLATFORM_ORIGIN: platform}
});
const entry = "/dist/" + basename(bootstrap.outputFiles[0].path);

// Compile common sources once. Local copies are cold-start insurance for each
// independent deployment. An online host resolves Platform's current release.
for (const app of targets.length ? targets : apps) {
    if (!apps.includes(app)) throw Error("Unknown target");
    const outdir = app + "/wwwroot/dist";
    await mkdir(outdir, {recursive: true});
    const files = [...bootstrap.outputFiles, ...shell.outputFiles, ...grid.outputFiles];
    let manifest;
    if (app !== "Platform") {
        const pages = JSON.parse(await readFile(app + "/pages.json", "utf8"));
        const result = await build({...common, entryPoints: ["Client/page.ts"],
            define: {PAGE_DEFINITIONS: JSON.stringify(pages)}});
        files.push(...result.outputFiles);
        manifest = {
            contract: "5", controls, module: "/dist/" + basename(result.outputFiles[0].path),
            views: Object.fromEntries(pages.map(({key}) => [key, "/views/" + key]))
        };
    }
    for (const file of files) await writeFile(outdir + "/" + basename(file.path), file.contents);
    if (manifest) await writeFile(outdir + "/manifest.json", JSON.stringify(manifest));
    await writeFile(outdir + "/shell.json", JSON.stringify({...release, host: app, bootstrap: entry}));
}
