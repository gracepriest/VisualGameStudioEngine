'use strict';

// ---------------------------------------------------------------------------
// webview-server.js: serves extension web pages, and the local files they use, to the IDE's browser control
//
// A page needs a real address: a browser refuses local files to a page that was handed to it as a string.
// Only this computer can reach the server (127.0.0.1), every page has its own unguessable path, and a page
// can read only the folders its extension allowed.
// ---------------------------------------------------------------------------

const crypto = require('crypto');
const fs = require('fs');
const http = require('http');
const path = require('path');

const MIME_TYPES = {
    '.css': 'text/css; charset=utf-8',
    '.gif': 'image/gif',
    '.htm': 'text/html; charset=utf-8',
    '.html': 'text/html; charset=utf-8',
    '.ico': 'image/x-icon',
    '.jpeg': 'image/jpeg',
    '.jpg': 'image/jpeg',
    '.js': 'text/javascript; charset=utf-8',
    '.json': 'application/json; charset=utf-8',
    '.map': 'application/json; charset=utf-8',
    '.mjs': 'text/javascript; charset=utf-8',
    '.mp3': 'audio/mpeg',
    '.mp4': 'video/mp4',
    '.otf': 'font/otf',
    '.png': 'image/png',
    '.svg': 'image/svg+xml',
    '.ttf': 'font/ttf',
    '.txt': 'text/plain; charset=utf-8',
    '.wasm': 'application/wasm',
    '.wav': 'audio/wav',
    '.webm': 'video/webm',
    '.webp': 'image/webp',
    '.woff': 'font/woff',
    '.woff2': 'font/woff2',
};

/** Runs in the page before any of its own code: the API a VS Code page expects to find. */
const PAGE_SCRIPT = `(function () {
    var state = __STATE__;
    var acquired = false;
    var waiting = [];
    function send(envelope) {
        waiting.push(JSON.stringify(envelope));
        flush();
    }
    function flush() {
        if (!waiting.length) return;
        if (typeof window.invokeCSharpAction !== 'function') { setTimeout(flush, 20); return; }
        waiting.splice(0).forEach(function (text) { window.invokeCSharpAction(text); });
    }
    window.acquireVsCodeApi = function () {
        if (acquired) throw new Error('An instance of the VS Code API has already been acquired');
        acquired = true;
        return Object.freeze({
            postMessage: function (message) { send({ kind: 'message', message: message }); },
            setState: function (value) { state = value; send({ kind: 'state', state: value }); return value; },
            getState: function () { return state; }
        });
    };
    window.addEventListener('click', function (event) {
        var link = event.target && event.target.closest && event.target.closest('a[href]');
        var href = link && link.getAttribute('href');
        if (!href || !/^command:/i.test(href)) return;
        event.preventDefault();
        send({ kind: 'command', href: href });
    }, true);
})();`;

const PAGE_STYLE = `body { background-color: transparent; color: var(--vscode-foreground);
font-family: var(--vscode-font-family); font-size: var(--vscode-font-size); margin: 0; padding: 0 20px; }
a { color: var(--vscode-textLink-foreground); }`;

/** Puts our script first, ahead of any Content-Security-Policy in the page, which would otherwise block it. */
function withPageApi(html, state) {
    // `<` is escaped so that saved state cannot close the script element.
    const json = (JSON.stringify(state) || 'undefined').replace(/</g, '\\u003c');
    const head = `<script>${PAGE_SCRIPT.replace('__STATE__', () => json)}</script><style>${PAGE_STYLE}</style>`;

    const opening = html.match(/<head(\s[^>]*)?>/i) || html.match(/<html(\s[^>]*)?>/i) || html.match(/<!doctype[^>]*>/i);
    if (!opening) return `<!DOCTYPE html>${head}${html}`;
    const at = opening.index + opening[0].length;
    return html.slice(0, at) + head + html.slice(at);
}

/** Whether a file is in one of the folders. Both sides have their links followed. */
function isInside(file, roots) {
    return roots.some(root => {
        let real;
        try { real = fs.realpathSync(root); } catch (_) { return false; }
        const relative = path.relative(real, file);
        return relative !== '..' && !relative.startsWith('..' + path.sep) && !path.isAbsolute(relative);
    });
}

class WebviewServer {
    constructor() {
        /** @type {Map<string, { html: string, state: any, roots: () => string[] }>} */
        this._pages = new Map();
        this._port = 0;
    }

    /** Resolves when pages can be served. After a failure pages have no address; nothing else depends on it. */
    start() {
        return new Promise(resolve => {
            const server = http.createServer((request, response) => this._answer(request, response));
            server.on('error', () => resolve(false));
            server.listen(0, '127.0.0.1', () => {
                this._port = server.address().port;
                server.unref();
                resolve(true);
            });
        });
    }

    get origin() { return this._port ? `http://127.0.0.1:${this._port}` : ''; }

    /**
     * @param {() => string[]} roots  The folders the page may read, asked for on every request.
     */
    addPage(roots) {
        const token = crypto.randomBytes(24).toString('hex');
        const page = { html: '', state: undefined, roots };
        this._pages.set(token, page);
        let revision = 0;

        return {
            /** Keeps the page's HTML. Answers its address, which changes each time so the browser loads it again. */
            setHtml: html => {
                page.html = String(html);
                return this._port ? `${this.origin}/${token}/page?${++revision}` : '';
            },
            setState: state => { page.state = state; },
            /** The address of a local file, for use in the page's HTML. */
            addressOf: file =>
                `${this.origin}/${token}/file/${file.replace(/\\/g, '/').split('/').map(encodeURIComponent).join('/')}`,
            remove: () => { this._pages.delete(token); },
        };
    }

    _answer(request, response) {
        const refuse = status => { response.writeHead(status); response.end(); };

        // A site that points its own name at 127.0.0.1 still sends its own name here.
        if (request.headers.host !== `127.0.0.1:${this._port}`) return refuse(403);
        if (request.method !== 'GET' && request.method !== 'HEAD') return refuse(405);

        const [, token, kind, ...rest] = request.url.split(/[?#]/)[0].split('/');
        const page = this._pages.get(token);
        if (!page) return refuse(404);

        if (kind === 'page') {
            response.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' });
            return response.end(request.method === 'HEAD' ? undefined : withPageApi(page.html, page.state));
        }
        if (kind !== 'file') return refuse(404);

        let file;
        try {
            const asked = rest.map(decodeURIComponent).join('/');
            // Looking at \\server\share signs in to that server, so a page must not get to choose one.
            const isShare = name => /^[\\/]{2}/.test(name);
            if (isShare(asked) && !page.roots().some(isShare)) return refuse(403);
            file = fs.realpathSync(asked);
            if (!fs.statSync(file).isFile()) return refuse(404);
        } catch (_) {
            return refuse(404);
        }
        if (!isInside(file, page.roots())) return refuse(403);

        response.writeHead(200, {
            'Content-Type': MIME_TYPES[path.extname(file).toLowerCase()] || 'application/octet-stream',
            'Cache-Control': 'no-cache',
        });
        if (request.method === 'HEAD') return response.end();
        return fs.createReadStream(file).on('error', () => response.destroy()).pipe(response);
    }
}

/** One for the whole host. */
const server = new WebviewServer();

module.exports = { server, WebviewServer, withPageApi };
