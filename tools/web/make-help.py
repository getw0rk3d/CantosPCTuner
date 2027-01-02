# The help pages https://cantospctuner.com/help and /es/help, one entry for every tool, from the same texts the program shows with F1.
#   $env:CANTOSPCTUNER_LANG='en'; bin\CantosPCTuner.exe --help-data en.json      (and 'es' for es.json)
#   python tools\web\make-help.py en.json es.json docs
# Then make-web.py, as for every change in docs\.
import sys,os,io,re,json,html
en,es,docs=sys.argv[1:4]
css=re.search(r':root\{[^\n]*\n@media \(prefers-color-scheme:light\)[^\n]*',io.open(os.path.join(docs,'index.html'),encoding='utf-8').read()).group(0)
T={'en':dict(lang='en',title='How every tool works - Cantos PC Tuner',desc='Every tool in Cantos PC Tuner explained in a few steps: what it does, where it is, and whether it changes anything on your PC.',h1='How every tool works',
  lead='%d tools, each in a few steps. In the program, press F1 in a tool’s window to see the same.',find='Search the tools',none='No tool matches that. Try another word.',where='Where it is',home='/',other='/es/help',otherword='Español',otherlang='es',path='/help',back='Start page',down='Download for free',rep='Report a problem',priv='Privacy',
  more=['Clean, programs and disk','This PC','Gaming','Overview, History and Settings']),
 'es':dict(lang='es',title='Cómo funciona cada herramienta - Cantos PC Tuner',desc='Cada herramienta de Cantos PC Tuner explicada en unos pasos: qué hace, dónde está y si cambia algo en tu PC.',h1='Cómo funciona cada herramienta',
  lead='%d herramientas, cada una en unos pasos. En el programa, pulsa F1 en la ventana de una herramienta para ver lo mismo.',find='Busca entre las herramientas',none='Ninguna herramienta coincide. Prueba con otra palabra.',where='Dónde está',home='/es',other='/help',otherword='English',otherlang='en',path='/es/help',back='Página principal',down='Descargar gratis',rep='Informar de un problema',priv='Privacidad',
  more=['Limpiar, programas y disco','Esta PC','Juegos','Vista general, Historial y Configuración'])}
e=html.escape; data={k:json.load(io.open(f,encoding='utf-8')) for k,f in (('en',en),('es',es))}
assert not data['en']['es'] and data['es']['es'] and [t['id'] for t in data['en']['tools']]==[t['id'] for t in data['es']['tools']]
place={}   # the group of each tool, by its place in English
for t in data['en']['tools']:
    w=t['where']; assert t['steps'],t['id']
    place[t['id']]=('tab',w[1]) if w[0]=='Repair' else ('more',{'This PC':1,'Gaming':2,'Overview':3,'History':3,'Settings':3}.get(w[0],0))
order=[]
for t in data['en']['tools']:
    if place[t['id']] not in order: order.append(place[t['id']])
order.sort(key=lambda g:(g[0]=='more',g[1] if g[0]=='more' else 0))
PAGE='''<!DOCTYPE html>
<html lang="@lang@">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>@title@</title>
<meta name="description" content="@desc@">
<link rel="icon" href="/img/icon.png">
<link rel="canonical" href="https://cantospctuner.com@path@">
<meta property="og:type" content="website">
<meta property="og:url" content="https://cantospctuner.com@path@">
<meta property="og:title" content="@title@">
<meta property="og:description" content="@desc@">
<script>if(/\\.github\\.io$/.test(location.hostname))location.replace("https://cantospctuner.com@path@"+location.hash)</script>
<link rel="alternate" hreflang="@otherlang@" href="https://cantospctuner.com@other@">
<style>
@css@
*{box-sizing:border-box}
html{scroll-padding-top:84px}
body{margin:0;background:var(--bg);color:var(--text);font:17px/1.6 "Segoe UI Variable Text","Segoe UI",system-ui,sans-serif}
a{color:var(--link)}
a:focus-visible,summary:focus-visible,input:focus-visible{outline:3px solid var(--link);outline-offset:3px;border-radius:4px}
.w{max-width:860px;margin:0 auto;padding:0 24px}
header{display:flex;align-items:center;gap:12px;padding:20px 0}
header img{width:32px;height:32px;display:block}
header b{font-size:18px;white-space:nowrap}
header>a{display:flex;align-items:center;gap:12px;color:inherit;text-decoration:none}
header nav{margin-left:auto;display:flex;gap:22px;font-size:15px}
header nav a{text-decoration:none}
header nav a:hover{text-decoration:underline}
h1{font:600 clamp(30px,4.6vw,46px)/1.12 "Segoe UI Variable Display","Segoe UI",system-ui,sans-serif;letter-spacing:-.02em;margin:40px 0 14px;text-wrap:balance}
.lead{font-size:19px;color:var(--dim);max-width:58ch;margin:0 0 24px}
.find{position:sticky;top:0;background:var(--bg);padding:12px 0;z-index:1}
.find input{width:100%;font:inherit;color:var(--text);background:var(--soft);border:1px solid var(--line);border-radius:8px;padding:12px 16px}
h2{font:600 25px/1.25 "Segoe UI Variable Display","Segoe UI",system-ui,sans-serif;margin:44px 0 6px}
details{border-bottom:1px solid var(--line)}
summary{cursor:pointer;font-weight:600;padding:14px 0}
summary span{display:block;font-weight:400;color:var(--dim);font-size:16px}
ol{margin:0 0 14px;padding-left:26px}
ol li{padding:3px 0}
details ul{list-style:none;margin:0 0 20px;padding:0;color:var(--dim);font-size:16px}
#none{color:var(--dim);margin:32px 0}
footer{border-top:1px solid var(--line);margin-top:64px;padding:26px 0 44px;color:var(--dim);font-size:15px;display:flex;flex-wrap:wrap;gap:8px 24px}
@media (max-width:560px){.w{padding:0 18px}header nav{gap:16px}header nav a:first-child{display:none}}
</style>
</head>
<body>
<div class="w">
<header><a href="@home@"><img src="/img/icon.png" alt=""><b>Cantos PC Tuner</b></a><nav><a href="@home@">@back@</a><a href="@other@" lang="@otherlang@" hreflang="@otherlang@">@otherword@</a></nav></header>
<main>
<h1>@h1@</h1>
<p class="lead">@lead@</p>
<div class="find"><input id="q" type="search" placeholder="@find@" aria-label="@find@" autocomplete="off"></div>
@tools@
<p id="none" hidden>@none@</p>
</main><footer><a href="https://github.com/getw0rk3d/CantosPCTuner/releases/latest/download/CantosPCTuner.zip">@down@</a><a href="https://github.com/getw0rk3d/CantosPCTuner/issues">@rep@</a><a href="https://github.com/getw0rk3d/CantosPCTuner#privacy">@priv@</a><span>Cantos PC Tuner</span></footer>
</div>
<script>
(function(){
var fold=function(s){return s.toLowerCase().normalize('NFD').replace(/[\\u0300-\\u036f]/g,'')},q=document.getElementById('q'),all=[].map.call(document.querySelectorAll('details'),function(d){return{d:d,t:fold(d.textContent)}});
q.addEventListener('input',function(){var w=fold(q.value).split(/\\s+/).filter(Boolean),n=0;all.forEach(function(x){var on=w.every(function(y){return x.t.indexOf(y)>=0});x.d.hidden=!on;if(on)n++});[].forEach.call(document.querySelectorAll('section'),function(s){s.hidden=!s.querySelector('details:not([hidden])')});document.getElementById('none').hidden=n>0});
function go(){var d=location.hash.length>1&&document.getElementById(decodeURIComponent(location.hash.slice(1)));if(d&&d.tagName=='DETAILS'){d.open=true;d.scrollIntoView()}}
addEventListener('hashchange',go);go();
document.addEventListener('toggle',function(ev){if(ev.target.open&&ev.target.id)history.replaceState(null,'','#'+ev.target.id)},true);
})();
</script>
</body>
</html>
'''
for k,d in data.items():
    s=T[k]; out=[]; tab={o['where'][1]:t['where'][1] for t,o in zip(d['tools'],data['en']['tools']) if o['where'][0]=='Repair'}
    for g in order:
        out.append('<section><h2>%s</h2>'%e(tab[g[1]] if g[0]=='tab' else s['more'][g[1]]))
        for t in d['tools']:
            if place[t['id']]!=g: continue
            li=lambda l:''.join('<li>%s</li>'%e(x) for x in l)
            out.append('<details id="%s"><summary>%s<span>%s</span></summary><ol>%s</ol><ul>%s</ul></details>'%(t['id'],e(t['name']),e(t['desc']),li(t['steps']),li(t['signs']+[s['where']+': '+' › '.join(t['where'])])))
        out.append('</section>')
    v=dict(s,css=css,tools='\n'.join(out),lead=s['lead']%len(d['tools'])); page=re.sub(r'@([a-z0-9]+)@',lambda m:v[m.group(1)],PAGE)
    f=os.path.join(docs,'help.html' if k=='en' else os.path.join('es','help.html')); os.makedirs(os.path.dirname(f),exist_ok=True); io.open(f,'w',encoding='utf-8',newline='\n').write(page); print(f,len(d['tools']),'tools',os.path.getsize(f)//1024,'KB')
