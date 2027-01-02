// Stable entry protocol. Keep product behavior in the release, outside this loader.
interface Release {
    contract: string;
    module: string;
    css: string;
}

declare const LOCAL_RELEASE: Release;
declare const PLATFORM_ORIGIN: string;

class ShellLoader {
    private async prepare(origin: string, local: boolean) {
        let css: HTMLLinkElement | undefined;
        const controller = new AbortController();
        let timer = 0;
        const timeout = new Promise<never>((_, reject) => {
            timer = window.setTimeout(() => {
                controller.abort();
                reject(Error("Shell request timed out"));
            }, 5000);
        });

        const load = async () => {
            let release = LOCAL_RELEASE;
            if (!local) {
                const response = await fetch(origin + "/dist/shell.json", {
                    signal: controller.signal, cache: "no-store", credentials: "omit", redirect: "error"
                });
                if (!response.ok) throw Error("Release unavailable");
                release = await response.json();
            }
            controller.signal.throwIfAborted();
            if (release.contract !== "1" || !/^\/dist\/shell-[\w-]+\.js$/.test(release.module) ||
                !/^\/dist\/theme-[\w-]+\.css$/.test(release.css)) {
                throw Error("Unsupported shell release");
            }

            const link = css = document.createElement("link");
            link.rel = "stylesheet";
            link.crossOrigin = "anonymous";
            link.media = "not all";
            link.href = origin + release.css;
            const styled = new Promise<void>((resolve, reject) => {
                link.onload = () => resolve();
                link.onerror = () => reject(Error("Theme unavailable"));
                document.head.append(link);
            });
            // Imported modules export a side-effect-free start function. A late
            // module cannot mount itself once we have selected the fallback.
            const [shell] = await Promise.all([import(origin + release.module), styled]);
            if (typeof shell.start !== "function") throw Error("Missing shell entry");
            return () => {
                link.media = "all";
                document.querySelector("#initial-style")?.remove();
                document.body.dataset.shellSource = local && document.body.dataset.host !== "Platform" ? "Local fallback" : "Platform";
                shell.start();
            };
        };
        try {
            return await Promise.race([load(), timeout]);
        } catch (error) {
            css?.remove();
            throw error;
        } finally {
            clearTimeout(timer);
        }
    }

    async run() {
        const origin = document.body.dataset.host === "Platform" ? location.origin : PLATFORM_ORIGIN;
        let start;
        try {
            start = await this.prepare(origin, document.body.dataset.host === "Platform");
        } catch (error) {
            console.warn("Loading the bundled shell", error);
            start = await this.prepare(location.origin, true);
        }
        start();
    }
}

new ShellLoader().run().catch(error => {
    console.error(error);
    document.body.textContent = "Unable to load the workspace. Reload to retry.";
});

// Registration is independent of startup. A worker is never needed to render.
if (window.isSecureContext && "serviceWorker" in navigator) {
    navigator.serviceWorker.register("/harbor-sw.js",{updateViaCache:"none"})
        .catch(() => console.info("Using HTTP cache and document memory"));
}
