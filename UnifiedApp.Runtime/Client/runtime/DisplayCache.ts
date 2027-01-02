import type { PageContext } from "../contracts";

interface Flags { compact:boolean; striped:boolean; expires:number }
const local = new Map<string,Flags>();

function readWorker(worker: ServiceWorker, key: string) {
    return new Promise<Flags | undefined>(resolve => {
        const channel = new MessageChannel();
        const finish = (flags?: Flags) => {
            clearTimeout(timer);
            channel.port1.close();
            resolve(flags);
        };
        const timer = setTimeout(finish,100);
        channel.port1.onmessage = event => finish(event.data);
        try { worker.postMessage({type:"display:get",key},[channel.port2]); }
        catch { finish(); }
    });
}

// The fresh, authorized page context provides the current opaque key.
// Display choices must never affect access, data projection or validation.
export async function displayFlags(context: PageContext, signal: AbortSignal) {
    const key = context.displayKey;
    const worker = navigator.serviceWorker?.controller;
    const item = {compact:context.compact === true, striped:context.striped === true};
    const matches = (f?: Flags) => f && f.expires > Date.now() && f.compact === item.compact && f.striped === item.striped;
    const hit = local.get(key);
    if (matches(hit)) return {...item,source:"document"};
    // Context is already authorized and contains the flags. Never delay
    // first render for an optional worker round trip.
    if (local.size >= 256) local.delete(local.keys().next().value!);
    local.set(key,{...item,expires:Date.now()+60000});
    if (worker) void readWorker(worker,key).then(shared => {
        if (!signal.aborted && !matches(shared)) worker.postMessage({type:"display:put",key,...item});
    }).catch(() => {});
    return {...item,source:"context"};
}
