// www.cantospctuner.com goes to cantospctuner.com, same page.
export default { fetch(request) { const u = new URL(request.url); return Response.redirect('https://cantospctuner.com' + u.pathname + u.search, 301); } };
