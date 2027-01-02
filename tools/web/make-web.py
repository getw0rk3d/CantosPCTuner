# The web page https://cantospctuner.com (Cloudflare). GitHub Pages also serves docs\, but only to send people on to that address.
# After a change in the tools or their help (src\HelpText.cs): --help-data in both languages, then tools\web\make-help.py
# After every change in docs\:
#   python tools\web\make-web.py cantospctuner.com docs <a folder outside the repo>
#   wrangler deploy -c <that folder>\wrangler.jsonc
# www\ (www.cantospctuner.com to cantospctuner.com) only needs its own wrangler deploy when it changes.
import sys,os,io,shutil,json,re
host,docs,out=sys.argv[1:4]; assert re.fullmatch(r'[a-z0-9-]+(\.[a-z0-9-]+)+',host),host
site=os.path.join(out,'site')
if os.path.isdir(site): shutil.rmtree(site)
shutil.copytree(docs,site,ignore=shutil.ignore_patterns('.*'))
def rd(p): return io.open(p,encoding='utf-8').read()
def wr(p,t): io.open(p,'w',encoding='utf-8',newline='\n').write(t)
old='<link rel="alternate" hreflang="'
for f,path,pic in (('index.html','/','en-over'),('es.html','/es','es-over')):
    t=rd(os.path.join(site,f)); title=re.search('<title>(.*?)</title>',t).group(1); desc=re.search('name="description" content="(.*?)"',t).group(1)
    u='https://'+host
    add=('<link rel="canonical" href="%s%s">\n<meta property="og:type" content="website">\n<meta property="og:url" content="%s%s">\n<meta property="og:title" content="%s">\n<meta property="og:description" content="%s">\n<meta property="og:image" content="%s/img/%s.webp">\n<meta name="twitter:card" content="summary_large_image">\n'%(u,path,u,path,title,desc,u,pic)
      +'<script>if(/\\.github\\.io$/.test(location.hostname))location.replace("%s%s"+location.hash)</script>\n'%(u,path))
    if 'rel="canonical"' not in t: assert t.count(old)==1,f; t=t.replace(old,add+old)   # docs has the tags itself once the address is live
    assert u+path in t,f; wr(os.path.join(site,f),t)
wr(os.path.join(site,'404.html'),'<!DOCTYPE html>\n<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Page not found - Cantos PC Tuner</title><style>body{margin:0;min-height:100vh;display:grid;place-content:center;text-align:center;font:17px/1.6 "Segoe UI",system-ui,sans-serif;background:#0f1218;color:#eef1f6}a{color:#79aefc}</style></head><body><h1>This page isn\'t here</h1><p><a href="/">Go to Cantos PC Tuner</a> · <a href="/es">En español</a></p></body></html>\n')
# no-transform: Cloudflare otherwise puts its visitor counter into the pages, and the page says 'no tracking'
wr(os.path.join(site,'_headers'),'/*\n  X-Content-Type-Options: nosniff\n  X-Frame-Options: DENY\n  Referrer-Policy: strict-origin-when-cross-origin\n  Cache-Control: public, max-age=0, must-revalidate, no-transform\n/img/*\n  ! Cache-Control\n  Cache-Control: public, max-age=86400\n')
shutil.copy(os.path.join(os.path.dirname(os.path.abspath(__file__)),'film.js'),out)
wr(os.path.join(out,'wrangler.jsonc'),json.dumps({'name':'cantos-pc-tuner','main':'./film.js','compatibility_date':'2026-10-01','workers_dev':False,'preview_urls':False,'assets':{'directory':'./site','binding':'ASSETS','run_worker_first':['/','/es','/es.html','/index.html','/help','/help.html','/es/help','/es/help.html','/img/film-*'],'not_found_handling':'404-page'},'routes':[{'pattern':host,'custom_domain':True}]},indent=2)+'\n')
print('ready for',host,sum(len(x[2]) for x in os.walk(site)),'files')
