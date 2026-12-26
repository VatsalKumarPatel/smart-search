namespace SmartSearch.Host;

internal static class Page
{
    public const string Html = """
<!doctype html><meta charset="utf-8"><title>Smart Search (Bedrock)</title>
<style>body{font:15px system-ui;max-width:900px;margin:2rem auto;padding:0 1rem}input{width:75%;padding:.6rem;font-size:15px}
button{padding:.6rem 1rem;font-size:15px}pre{background:#f4f4f6;padding:1rem;overflow:auto;border-radius:6px}h3{margin-bottom:.2rem}.err{color:#b00020}</style>
<h2>Smart Search</h2>
<p>Ask a question; Bedrock builds a query plan, the server validates it and shows the SQL it would run.</p>
<input id="q" value="last visit for vatsal and no shows last month" autofocus>
<button onclick="go()">Search</button>
<div id="out"></div>
<script>
async function go(){
  const out=document.getElementById('out'); out.textContent='Thinking...';
  const r=await fetch('/api/plan',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({question:document.getElementById('q').value})});
  const j=await r.json().catch(()=>({error:'HTTP '+r.status}));
  if(!r.ok||j.error||j.detail){out.innerHTML='<p class=err></p>';out.firstChild.textContent=j.detail||j.error||('HTTP '+r.status);return}
  out.innerHTML='';
  const add=(t,x,pre)=>{const h=document.createElement('h3');h.textContent=t;out.append(h);const e=document.createElement(pre?'pre':'p');e.textContent=x;out.append(e)};
  j.parts.forEach(p=>{add(p.title,p.valid?p.interpretedAs:'Rejected: '+p.errors.join('; '));if(p.sql)add('SQL',p.sql,1)});
  add('Plan',JSON.stringify(j.plan,null,2),1); add('Tokens','in '+j.tokens.input+' / out '+j.tokens.output);
}
document.getElementById('q').addEventListener('keydown',e=>{if(e.key==='Enter')go()});
</script>
""";
}
