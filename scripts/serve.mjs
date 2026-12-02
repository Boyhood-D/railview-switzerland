import { createServer } from "node:http";
import { readFile } from "node:fs/promises";

const pages = new Map([
  ["/", ["index.html", "text/html; charset=utf-8"]],
  ["/style.css", ["style.css", "text/css; charset=utf-8"]],
  ["/railview.svg", ["railview.svg", "image/svg+xml"]],
]);

createServer(async (request, response) => {
  const page = pages.get(request.url?.split("?")[0]);
  if (!page) {
    response.writeHead(404).end();
    return;
  }
  try {
    const [file, type] = page;
    const body = await readFile(new URL(`../public/${file}`, import.meta.url));
    response.writeHead(200, { "Content-Type": type }).end(body);
  } catch {
    response.writeHead(500).end();
  }
}).listen(4173, "127.0.0.1", () => {
  console.log("RailView Switzerland is running at http://127.0.0.1:4173");
});
