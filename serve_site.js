// Serves the website (docs/) on localhost for previewing: node serve_site.js [port]. No packages needed.
// Caching is off, so a refresh shows edits right away
const http = require("http");
const fs = require("fs");
const path = require("path");

const root = path.join(__dirname, "docs");
const port = Number(process.argv[2] || 8000);
const types = {
  ".html": "text/html; charset=utf-8", ".css": "text/css", ".js": "text/javascript", ".json": "application/json",
  ".png": "image/png", ".jpg": "image/jpeg", ".gif": "image/gif", ".svg": "image/svg+xml", ".ico": "image/x-icon",
  ".ttf": "font/ttf", ".woff": "font/woff", ".woff2": "font/woff2", ".mp4": "video/mp4", ".webm": "video/webm", ".txt": "text/plain",
};

http.createServer((req, res) => {
  let file = path.join(root, decodeURIComponent(req.url.split(/[?#]/)[0]));
  if (file !== root && !file.startsWith(root + path.sep)) {
    res.writeHead(403);
    return res.end();
  }
  if (fs.existsSync(file) && fs.statSync(file).isDirectory()) file = path.join(file, "index.html");
  fs.readFile(file, (err, data) => {
    if (err) {
      res.writeHead(404);
      return res.end("Not found");
    }
    res.writeHead(200, { "Content-Type": types[path.extname(file).toLowerCase()] || "application/octet-stream", "Cache-Control": "no-store" });
    res.end(data);
  });
}).listen(port, "127.0.0.1", () => console.log(`Serving the website at http://127.0.0.1:${port}/`));
