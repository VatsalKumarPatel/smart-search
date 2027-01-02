import { spawn } from "node:child_process";
const apps = ["CoreApp", "Billing", "Medical", "Clinical", "Platform"];
const configuration = process.argv.includes("--release") ? "Release" : "Debug";
const skipped = process.env.DEMO_SKIP_APP;
const hosts = apps.flatMap((app,index) => app === skipped ? [] : [spawn("dotnet", [
    `bin/${configuration}/net8.0/${app}.dll`, "--urls", "http://localhost:" + (app === "Platform" ? 5310 : 5311 + index)
], { cwd: app, stdio: "inherit" })]);

function stop() { for (const host of hosts) if (host.exitCode === null) host.kill(); }
for (const host of hosts) host.on("exit", (code,signal) => {
    if (code) process.exitCode = code;
    console.log("Host exited",host.pid,code ?? signal,"— other hosts remain independent");
});
process.on("SIGINT", stop);
process.on("SIGTERM", stop);

async function warm(app,index) {
    const origin = "http://localhost:" + (app === "Platform" ? 5310 : 5311 + index);
    for (let i=0; i<80; i++) {
        try {
            const entry = await fetch(origin,{signal:AbortSignal.timeout(1500)});
            if (!entry.ok) throw Error("Entry");
            await entry.text();
            if (app !== "Platform") {
                const session = await fetch(origin+"/demo/session",{method:"POST",headers:{"Content-Type":"application/json"},
                    body:JSON.stringify({partner:"Hospital",role:"Administrator",patient:"P001"}),signal:AbortSignal.timeout(3000)});
                if (!session.ok) throw Error("Session");
                const {token,pages} = await session.json();
                const key = pages.find(p=>p.primary)?.key;
                if (key) await Promise.all(["/views/"+key,"/api/"+key+"/context","/api/"+key].map(async path => {
                    const r = await fetch(origin+path,{headers:{Authorization:"Bearer "+token},signal:AbortSignal.timeout(3000)});
                    if (!r.ok) throw Error(path);
                    await r.text();
                }));
            }
            console.log(app+" warmed");
            return;
        } catch { await new Promise(resolve=>setTimeout(resolve,250)); }
    }
    console.warn(app+" warmup incomplete");
}
if (process.argv.includes("--warm")) await Promise.all(apps.map((app,index)=>app === skipped ? undefined : warm(app,index)));
