const http = require('node:http');
const { readFile } = require('node:fs/promises');
const path = require('node:path');

const assets = new Map([
  ['/index.html', 'text/html'],
  ['/pilot.css', 'text/css'],
  ['/pilot.js', 'text/javascript'],
  ['/stories.json', 'application/json'],
]);

function createPilotServer() {
  return http.createServer(async (request, response) => {
    const url = request.url.split('?')[0];
    const file = url === '/' ? '/index.html' : url;
    response.setHeader('Cache-Control', 'no-store');
    response.setHeader('X-Content-Type-Options', 'nosniff');
    response.setHeader('Content-Security-Policy', "default-src 'self'; frame-ancestors 'none'; form-action 'none'; base-uri 'none'; object-src 'none'");
    if (!assets.has(file) || !['GET', 'HEAD'].includes(request.method)) {
      response.writeHead(404).end();
      return;
    }
    try {
      const body = await readFile(path.join(__dirname, file.slice(1)));
      response.writeHead(200, { 'Content-Type': `${assets.get(file)}; charset=utf-8` });
      response.end(body);
    } catch {
      response.writeHead(500).end('Pilot asset unavailable. Check the local installation.');
    }
  });
}

if (require.main === module) {
  createPilotServer().listen(4173, '127.0.0.1', () => {
    console.log('Understanding Feed pilot: http://127.0.0.1:4173/ (Ctrl+C to stop)');
  });
}

module.exports = { createPilotServer };
