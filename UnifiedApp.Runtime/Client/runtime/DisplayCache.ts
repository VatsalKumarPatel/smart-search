import type { Service } from "../data";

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
export async function displayFlags(service: Service, key: string, signal: AbortSignal) {
    const worker = navigator.serviceWorker?.controller;
    const hit = local.get(key);
    if (hit && hit.expires > Date.now()) return {...hit,source:"document"};
    const shared = worker && await readWorker(worker,key);
    if (shared && shared.expires > Date.now()) return {...shared,source:"worker"};
    try {
        const response = await service.app.request(service.endpoint + "/display", {
            signal:AbortSignal.any([signal,AbortSignal.timeout(1500)])
        });
        if (response.ok) {
            const data = await response.json();
            if (data.displayKey === key) {
                const item = {compact:data.compact === true,striped:data.striped === true};
                if (local.size >= 256) local.delete(local.keys().next().value!);
                local.set(key,{...item,expires:Date.now()+60000});
                worker?.postMessage({type:"display:put",key,...item});
                return {...item,source:"network"};
            }
        }
    } catch { signal.throwIfAborted(); }
    return {compact:false,striped:false,source:"default"};
}
