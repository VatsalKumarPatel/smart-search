import { spawn } from "node:child_process";

const apps = ["CoreApp", "Billing", "Medical", "Clinical", "Platform"];
const hosts = apps.map((app, index) => spawn("dotnet", [
    "bin/Debug/net8.0/" + app + ".dll", "--urls", "http://localhost:" + (app === "Platform" ? 5310 : 5311 + index)
], { cwd: app, stdio: "inherit" }));

function stop() {
    for (const host of hosts) if (host.exitCode === null) host.kill();
}
for (const host of hosts) host.on("exit", code => {
    if (code) process.exitCode = code;
    stop();
});
process.on("SIGINT", stop);
process.on("SIGTERM", stop);
