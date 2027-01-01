'use strict';

// ---------------------------------------------------------------------------
// main.js — Extension Host entry point
//
// Replaces the monolithic ExtensionHostMain.js. Launches a JSON-RPC server
// that manages VS Code-compatible extensions for the Avalonia IDE.
// ---------------------------------------------------------------------------

const path = require('path');
const fs = require('fs');
const Module = require('module');

const rpc = require('./rpc');

// ---------------------------------------------------------------------------
// Console isolation — MUST stay above every other require in this file.
// ---------------------------------------------------------------------------
// stdout IS the JSON-RPC channel: rpc.js writes `Content-Length` framed messages
// straight to process.stdout. Node's console writes to that same stream, so an
// extension calling console.log emits raw text into the middle of a frame. The
// IDE can then no longer parse the message, the connection drops, stdin ends,
// and rpc.js's `process.stdin.on('end')` handler exits the process — with code
// ZERO, so the host dies and the failure reads as a clean shutdown rather than a
// crash.
//
// console.log is the single most common thing extension code does; real VS Code
// shims console inside its extension host for exactly this reason. One logging
// line in one extension's activate() was enough to take the whole host down.
//
// Everything is routed to the `log` notification instead, which the IDE already
// surfaces in its Output pane, using the same { level, message } shape main.js
// itself sends.
(function isolateConsoleFromTheRpcChannel() {
    const util = require('util');
    let sending = false;

    function forward(level) {
        return function (...args) {
            // A failure while logging must never re-enter logging.
            if (sending) return;
            sending = true;
            try {
                rpc.sendNotification('log', {
                    level,
                    message: args
                        .map((a) => (typeof a === 'string' ? a : util.inspect(a, { depth: 2 })))
                        .join(' '),
                });
            } catch (_) {
                // Losing a log line is acceptable; losing the host is not.
            } finally {
                sending = false;
            }
        };
    }

    console.log = forward('info');
    console.info = forward('info');
    console.warn = forward('warn');
    console.error = forward('error');
    console.debug = forward('debug');
    console.trace = forward('debug');
})();

const { DocumentManager } = require('./document-manager');
const { createVscodeApi, createMemento } = require('./vscode-api/index');
const { EventEmitter, CancellationTokenSource } = require('./vscode-api/event');
const { runRegistered } = require('./vscode-api/commands');
const { validateInput } = require('./vscode-api/dialogs');
const webviewServer = require('./webview-server').server;
const Uri = require('./utils/uri');

// Optional: provider-registry may not exist yet
let ProviderRegistry = null;
try {
    const mod = require('./provider-registry');
    ProviderRegistry = mod.ProviderRegistry || mod;
} catch (_) { /* provider-registry.js not yet created */ }

// Optional: types module
let types = {};
try { types = require('./vscode-api/types'); } catch (_) { /* types.js not yet created */ }

// ---------------------------------------------------------------------------
// Global state
// ---------------------------------------------------------------------------

const documentManager = new DocumentManager();
const providerRegistry = ProviderRegistry ? new ProviderRegistry() : null;

/** Map<extensionId, { path, isActive, exports, module, context, facade, pkg }> */
const loadedExtensions = new Map();

/** Map<extensionId, { api: vscode API facade, root: the extension's folder }> */
const extensionFacades = new Map();

/** Set while an extension's main file loads, for a require('vscode') from a file outside the extension's own folder */
let currentActivatingExtensionId = null;

/** Map<extensionId, { path, subscriptions, cancelled }>: activate() was called and has not come back yet */
const pendingActivations = new Map();

/** The API of the extension whose file is asking for 'vscode' right now: several can be starting at once */
let requestingFacade = null;

function facadeOfFile(file) {
    if (!file) return null;
    for (const facade of extensionFacades.values()) {
        if (file.startsWith(facade.root)) return facade.api;
    }
    return null;
}

/** The APIs of every extension, the ones still starting included: activate() may already need the IDE's answers */
function* allFacades() {
    for (const facade of extensionFacades.values()) yield facade.api;
}

/** What a view or page id leads to, in whichever extension made it */
function findInWindows(list, id) {
    for (const api of allFacades()) {
        const found = api.window[list].get(id);
        if (found) return found;
    }
    return undefined;
}

/** { document, selection } of the editor in front, or null */
let activeEditor = null;

/** Workspace folders received from IDE */
let workspaceFolders = [];

/** Global configuration snapshot */
let globalConfig = null;

// ---------------------------------------------------------------------------
// require('vscode') hook
//
// When an extension does `const vscode = require('vscode')`, Node resolves
// the module name to the literal string 'vscode' and then hits the cache
// proxy, which returns the correct per-extension facade.
// ---------------------------------------------------------------------------

const originalResolve = Module._resolveFilename;

Module._resolveFilename = function (request, parent) {
    if (request === 'vscode') {
        requestingFacade = facadeOfFile(parent && parent.filename);
        return 'vscode';
    }
    return originalResolve.apply(this, arguments);
};

// Proxy the module cache so that require.cache['vscode'] returns the
// correct facade for whichever extension is currently being activated or
// is requiring it.
const realCache = Module._cache;
let _cachedCacheProxy = null;

Object.defineProperty(Module, '_cache', {
    get() {
        if (!_cachedCacheProxy) {
            _cachedCacheProxy = new Proxy(realCache, {
            get(target, prop) {
                if (prop === 'vscode') {
                    if (requestingFacade) {
                        return { id: 'vscode', filename: 'vscode', loaded: true, exports: requestingFacade };
                    }
                    // During activation we know exactly which extension is loading
                    if (currentActivatingExtensionId && extensionFacades.has(currentActivatingExtensionId)) {
                        return {
                            id: 'vscode',
                            filename: 'vscode',
                            loaded: true,
                            exports: extensionFacades.get(currentActivatingExtensionId).api,
                        };
                    }
                    // Fallback: return the last-activated extension's facade
                    const lastId = [...extensionFacades.keys()].pop();
                    if (lastId) {
                        return {
                            id: 'vscode',
                            filename: 'vscode',
                            loaded: true,
                            exports: extensionFacades.get(lastId).api,
                        };
                    }
                    return undefined;
                }
                return target[prop];
            },
            set(target, prop, value) {
                target[prop] = value;
                return true;
            },
            has(target, prop) {
                return prop === 'vscode' || prop in target;
            },
        });
        }
        return _cachedCacheProxy;
    },
});

// ---------------------------------------------------------------------------
// Extension lifecycle
// ---------------------------------------------------------------------------

/**
 * Activate an extension by path and id.
 * @param {string} extensionPath  Absolute path to the extension folder
 * @param {string} extensionId    Unique extension identifier
 * @returns {Promise<object>}
 */
async function activateExtension(extensionPath, extensionId) {
    const pending = { path: extensionPath, subscriptions: [], cancelled: false };
    try {
        // 1. Locate package.json (root or extension/ subfolder for extracted VSIX)
        let pkgPath = path.join(extensionPath, 'package.json');
        if (!fs.existsSync(pkgPath)) {
            const altPath = path.join(extensionPath, 'extension', 'package.json');
            if (fs.existsSync(altPath)) {
                extensionPath = path.join(extensionPath, 'extension');
                pkgPath = altPath;
            } else {
                throw new Error(`package.json not found in ${extensionPath}`);
            }
        }

        const pkg = JSON.parse(fs.readFileSync(pkgPath, 'utf8'));

        // 2. If no main field → static-only extension (theme, snippet, grammar)
        const mainField = pkg.main || pkg.browser;
        if (!mainField) {
            loadedExtensions.set(extensionId, {
                path: extensionPath,
                isActive: true,
                exports: {},
                module: null,
                context: null,
                facade: null,
                pkg,
            });
            return { activated: true, hasMain: false };
        }

        const mainPath = path.resolve(extensionPath, mainField);
        if (!fs.existsSync(mainPath) && !fs.existsSync(mainPath + '.js')) {
            // Entry point referenced but file missing — treat as static
            loadedExtensions.set(extensionId, {
                path: extensionPath,
                isActive: true,
                exports: {},
                module: null,
                context: null,
                facade: null,
                pkg,
            });
            return { activated: true, hasMain: false };
        }

        // 3. Create per-extension VS Code API facade
        const facade = createVscodeApi(
            extensionId,
            extensionPath,
            rpc,
            documentManager,
            providerRegistry,
            globalConfig,
            pkg
        );
        if (activeEditor) facade.window._setActiveEditor(activeEditor.document, activeEditor.selection);

        // 4. Set workspace folders on the facade
        if (workspaceFolders.length > 0) {
            facade.workspace._setWorkspaceFolders(workspaceFolders);
        }

        // 5. Wire extensions.getExtension so this extension can query others
        wireExtensionsApi(facade);

        // 6. Store facade in map before require so nested requires see it
        extensionFacades.set(extensionId, { api: facade, root: path.resolve(extensionPath) + path.sep });
        pending.path = extensionPath;
        pendingActivations.set(extensionId, pending);

        // 7. Require the extension module
        let extensionModule;
        currentActivatingExtensionId = extensionId;
        try {
            extensionModule = require(mainPath);
        } finally {
            currentActivatingExtensionId = null;
        }

        // 8. Create ExtensionContext
        const subscriptions = pending.subscriptions;
        const context = createExtensionContext(extensionId, extensionPath, subscriptions, facade, pkg);

        // 9. Call activate()
        let exports = {};
        if (typeof extensionModule.activate === 'function') {
            exports = (await Promise.resolve(extensionModule.activate(context))) || {};
        }

        // Disabled, removed or replaced while it was starting: it must not come alive now.
        if (pending.cancelled) {
            await callDeactivate(extensionModule);
            disposeAll(subscriptions);
            facade.window._disposeAll();
            return { activated: false, error: 'It was stopped while it was starting' };
        }
        pendingActivations.delete(extensionId);

        // 10. Store everything
        loadedExtensions.set(extensionId, {
            path: extensionPath,
            isActive: true,
            exports,
            module: extensionModule,
            context,
            facade,
            pkg,
        });

        // 11. Notify IDE
        rpc.sendNotification('extensionActivated', { extensionId });

        return { activated: true, hasMain: true };
    } catch (err) {
        disposeAll(pending.subscriptions);
        // Not when it was stopped: a newer version may have these places by now.
        if (!pending.cancelled) {
            const facade = extensionFacades.get(extensionId);
            if (facade) facade.api.window._disposeAll();
            pendingActivations.delete(extensionId);
            extensionFacades.delete(extensionId);
        }
        rpc.sendNotification('log', {
            level: 'error',
            message: `Failed to activate ${extensionId}: ${err.message}\n${err.stack || ''}`,
        });
        return { activated: false, error: err.message };
    }
}

/** Calls an extension's deactivate(), which may throw or never come back. Answers what went wrong, if anything. */
async function callDeactivate(extensionModule) {
    if (!extensionModule || typeof extensionModule.deactivate !== 'function') return undefined;
    let timer;
    try {
        await Promise.race([
            extensionModule.deactivate(),
            new Promise((_, reject) => {
                timer = setTimeout(() => reject(new Error('deactivate() did not finish')), 3000);
            }),
        ]);
        return undefined;
    } catch (err) {
        return (err && err.message) || 'deactivate() failed';
    } finally {
        clearTimeout(timer);
    }
}

function disposeAll(subscriptions) {
    for (const sub of subscriptions.splice(0)) {
        try { sub.dispose(); } catch (_) { /* best effort */ }
    }
}

/** Its files may be replaced in place; Node would go on answering require() with the old ones. */
function forgetFiles(extensionPath) {
    const root = path.resolve(extensionPath) + path.sep;
    for (const file of Object.keys(realCache)) {
        if (file.startsWith(root)) delete realCache[file];
    }
}

/**
 * Deactivate a single extension.
 */
async function deactivateExtension(extensionId) {
    const pending = pendingActivations.get(extensionId);
    if (pending) {
        pending.cancelled = true;
        pendingActivations.delete(extensionId);
        const { api } = extensionFacades.get(extensionId);
        extensionFacades.delete(extensionId);
        disposeAll(pending.subscriptions);
        api.window._disposeAll();
        forgetFiles(pending.path);
        return { deactivated: true };
    }

    const ext = loadedExtensions.get(extensionId);
    if (!ext) {
        return { deactivated: false, error: 'Extension not loaded' };
    }

    // Gone from here on, whatever its own deactivate() does: an update is about to load the new version.
    loadedExtensions.delete(extensionId);

    const error = await callDeactivate(ext.module);
    if (ext.context) disposeAll(ext.context.subscriptions);
    if (ext.facade) ext.facade.window._disposeAll();
    extensionFacades.delete(extensionId);
    forgetFiles(ext.path);

    return error ? { deactivated: true, error } : { deactivated: true };
}

/**
 * Deactivate all loaded extensions.
 */
async function deactivateAll() {
    // Together: the IDE waits five seconds for all of them.
    await Promise.all([...loadedExtensions.keys()].map(id => deactivateExtension(id)));
}

// ---------------------------------------------------------------------------
// ExtensionContext factory
// ---------------------------------------------------------------------------

/** Where an extension keeps its data: outside its own folder, which an update replaces. */
function storageFolders(extensionId, extensionPath) {
    const root = process.env.VGS_EXTENSION_STORAGE;
    if (!root) {
        return { storage: path.join(extensionPath, '.storage'), global: path.join(extensionPath, '.global-storage'), saved: false };
    }
    const own = path.join(root, extensionId);
    const workspace = workspaceFolders.length
        ? require('crypto').createHash('sha256').update(String(workspaceFolders[0].uri)).digest('hex').slice(0, 16)
        : null;
    return {
        storage: path.join(own, 'workspaces', workspace || 'none'), global: path.join(own, 'global'), saved: true, workspace,
    };
}

function createExtensionContext(extensionId, extensionPath, subscriptions, facade, pkg) {
    const extensionUri = Uri.file(extensionPath);
    const folders = storageFolders(extensionId, extensionPath);
    const storagePath = folders.storage;
    const globalStoragePath = folders.global;
    const logPath = path.join(path.dirname(globalStoragePath), '.logs');
    const secretsChanged = new EventEmitter();

    return {
        subscriptions,
        extensionPath,
        extensionUri,
        storagePath,
        storageUri: Uri.file(storagePath),
        globalStoragePath,
        globalStorageUri: Uri.file(globalStoragePath),
        logPath,
        logUri: Uri.file(logPath),
        extensionMode: 1, // Production
        workspaceState: createMemento(folders.saved && folders.workspace ? path.join(storagePath, 'state.json') : undefined),
        globalState: createMemento(folders.saved ? path.join(globalStoragePath, 'state.json') : undefined),

        asAbsolutePath(relativePath) {
            return path.join(extensionPath, relativePath);
        },

        get extension() {
            return {
                id: extensionId,
                extensionUri,
                extensionPath,
                isActive: true,
                packageJSON: pkg,
                extensionKind: 1, // UI
                exports: loadedExtensions.has(extensionId)
                    ? loadedExtensions.get(extensionId).exports
                    : {},
            };
        },

        // Secrets — proxy to IDE via RPC
        secrets: {
            async get(key) {
                const value = await rpc.sendRequest('secrets/get', { extensionId, key });
                return value === null ? undefined : value;
            },
            async store(key, value) {
                await rpc.sendRequest('secrets/store', { extensionId, key, value: String(value) });
                secretsChanged.fire({ key });
            },
            async delete(key) {
                await rpc.sendRequest('secrets/delete', { extensionId, key });
                secretsChanged.fire({ key });
            },
            onDidChange: secretsChanged.event,
        },

        // Environment variables for the extension
        environmentVariableCollection: {
            persistent: true,
            replace() {},
            append() {},
            prepend() {},
            get() { return undefined; },
            forEach() {},
            delete() {},
            clear() {},
            [Symbol.iterator]() { return [][Symbol.iterator](); },
        },
    };
}

// ---------------------------------------------------------------------------
// Wire extensions.getExtension / extensions.all on a facade
// ---------------------------------------------------------------------------

function wireExtensionsApi(facade) {
    facade.extensions.getExtension = function (id) {
        const ext = loadedExtensions.get(id);
        if (!ext) return undefined;
        return {
            id,
            extensionPath: ext.path,
            extensionUri: Uri.file(ext.path),
            isActive: ext.isActive,
            exports: ext.exports,
            packageJSON: ext.pkg,
            extensionKind: 1,
            activate() {
                // Already active
                return Promise.resolve(ext.exports);
            },
        };
    };

    facade.extensions.all = new Proxy([], {
        get(target, prop) {
            if (prop === 'length') return loadedExtensions.size;
            if (prop === Symbol.iterator) {
                return function* () {
                    for (const [id, ext] of loadedExtensions) {
                        yield {
                            id,
                            extensionPath: ext.path,
                            extensionUri: Uri.file(ext.path),
                            isActive: ext.isActive,
                            exports: ext.exports,
                            packageJSON: ext.pkg,
                            extensionKind: 1,
                        };
                    }
                };
            }
            if (typeof prop === 'string' && /^\d+$/.test(prop)) {
                const idx = parseInt(prop, 10);
                const entries = [...loadedExtensions.entries()];
                if (idx >= 0 && idx < entries.length) {
                    const [id, ext] = entries[idx];
                    return {
                        id,
                        extensionPath: ext.path,
                        extensionUri: Uri.file(ext.path),
                        isActive: ext.isActive,
                        exports: ext.exports,
                        packageJSON: ext.pkg,
                        extensionKind: 1,
                    };
                }
                return undefined;
            }
            // Array methods like forEach, map, filter
            if (typeof Array.prototype[prop] === 'function') {
                const arr = [];
                for (const [id, ext] of loadedExtensions) {
                    arr.push({
                        id,
                        extensionPath: ext.path,
                        extensionUri: Uri.file(ext.path),
                        isActive: ext.isActive,
                        exports: ext.exports,
                        packageJSON: ext.pkg,
                        extensionKind: 1,
                    });
                }
                return arr[prop].bind(arr);
            }
            return target[prop];
        },
    });
}

// ---------------------------------------------------------------------------
// RPC Request Handlers (IDE → Host)
// ---------------------------------------------------------------------------

rpc.onRequest('initialize', (params) => {
    if (params.workspaceFolders) {
        workspaceFolders = params.workspaceFolders;
        for (const api of allFacades()) api.workspace._setWorkspaceFolders(workspaceFolders);
    }
    if (params.configuration) {
        globalConfig = params.configuration;
        for (const api of allFacades()) api.workspace._pushConfiguration(params.configuration);
    }
    return {
        capabilities: {
            commands: true,
            providers: true,
            treeViews: true,
            webviews: true,
        },
    };
});

rpc.onRequest('activateExtension', async (params) => {
    return await activateExtension(params.extensionPath, params.extensionId);
});

rpc.onRequest('deactivateExtension', async (params) => {
    return await deactivateExtension(params.extensionId);
});

rpc.onRequest('executeCommand', params => runRegistered(params.command, params.args));

rpc.onRequest('fireActivationEvent', async (params) => {
    const event = params.event;
    const results = [];
    for (const [id, ext] of loadedExtensions) {
        if (!ext.pkg || !ext.pkg.activationEvents) continue;
        if (ext.pkg.activationEvents.includes(event) || ext.pkg.activationEvents.includes('*')) {
            results.push(id);
        }
    }
    return { notified: results };
});

rpc.onRequest('heartbeat', () => {
    return true;
});

rpc.onRequest('shutdown', async () => {
    await deactivateAll();
    process.exit(0);
});

// ---------------------------------------------------------------------------
// Provider request handlers (textDocument/* → providerRegistry)
// ---------------------------------------------------------------------------

const providerRequestTypes = [
    ['textDocument/completion', 'completion', (p, doc) => ({
        document: doc,
        position: makePosition(p.position),
        context: p.context,
    })],
    ['textDocument/hover', 'hover', (p, doc) => ({
        document: doc,
        position: makePosition(p.position),
    })],
    ['textDocument/definition', 'definition', (p, doc) => ({
        document: doc,
        position: makePosition(p.position),
    })],
    ['textDocument/references', 'references', (p, doc) => ({
        document: doc,
        position: makePosition(p.position),
        context: p.context || { includeDeclaration: true },
    })],
    ['textDocument/formatting', 'documentFormatting', (p, doc) => ({
        document: doc,
        options: p.options || {},
    })],
    ['textDocument/rangeFormatting', 'documentRangeFormatting', (p, doc) => ({
        document: doc,
        range: makeRange(p.range),
        options: p.options || {},
    })],
    ['textDocument/codeAction', 'codeAction', (p, doc) => ({
        document: doc,
        range: makeRange(p.range),
        context: p.context || { diagnostics: [] },
    })],
    ['textDocument/codeLens', 'codeLens', (p, doc) => ({
        document: doc,
    })],
    ['textDocument/documentSymbol', 'documentSymbol', (p, doc) => ({
        document: doc,
    })],
    ['textDocument/signatureHelp', 'signatureHelp', (p, doc) => ({
        document: doc,
        position: makePosition(p.position),
        context: p.context,
    })],
    ['textDocument/rename', 'rename', (p, doc) => ({
        document: doc,
        position: makePosition(p.position),
        newName: p.newName,
    })],
    ['textDocument/foldingRange', 'foldingRange', (p, doc) => ({
        document: doc,
    })],
    ['textDocument/documentLink', 'documentLink', (p, doc) => ({
        document: doc,
    })],
    ['textDocument/selectionRange', 'selectionRange', (p, doc) => ({
        document: doc,
        positions: (p.positions || []).map(makePosition),
    })],
    ['textDocument/inlayHint', 'inlayHint', (p, doc) => ({
        document: doc,
        range: makeRange(p.range),
    })],
    ['textDocument/semanticTokens', 'semanticTokens', (p, doc) => ({
        document: doc,
    })],
    ['textDocument/documentHighlight', 'documentHighlight', (p, doc) => ({
        document: doc,
        position: makePosition(p.position),
    })],
    ['textDocument/linkedEditingRange', 'linkedEditingRange', (p, doc) => ({
        document: doc,
        position: makePosition(p.position),
    })],
    ['textDocument/prepareCallHierarchy', 'callHierarchy', (p, doc) => ({
        document: doc,
        position: makePosition(p.position),
    })],
    ['textDocument/prepareTypeHierarchy', 'typeHierarchy', (p, doc) => ({
        document: doc,
        position: makePosition(p.position),
    })],
    ['workspace/symbol', 'workspaceSymbol', (p) => ({
        query: p.query,
    })],
];

// Helper: create a Position from { line, character }
function makePosition(pos) {
    if (!pos) return { line: 0, character: 0 };
    // Use types.Position if available, otherwise plain object
    if (types.Position) return new types.Position(pos.line, pos.character);
    return { line: pos.line, character: pos.character };
}

// Helper: create a Range from { start, end }
function makeRange(range) {
    if (!range) return { start: { line: 0, character: 0 }, end: { line: 0, character: 0 } };
    if (types.Range) {
        return new types.Range(
            range.start.line, range.start.character,
            range.end.line, range.end.character
        );
    }
    return {
        start: { line: range.start.line, character: range.start.character },
        end: { line: range.end.line, character: range.end.character },
    };
}

// Register all provider request handlers
for (const [method, type, paramMapper] of providerRequestTypes) {
    rpc.onRequest(method, async (params, requestId) => {
        // If no provider registry, return null
        if (!providerRegistry || typeof providerRegistry.dispatchRequest !== 'function') {
            return null;
        }

        const isWorkspaceRequest = type === 'workspaceSymbol';
        const doc = isWorkspaceRequest ? null : documentManager.getDocument(params.uri);

        if (!doc && !isWorkspaceRequest) {
            // Say so. A document miss and "no provider had anything to say" both used to return
            // null here, and the two are indistinguishable from the IDE — which is how a permanent
            // key mismatch between the IDE's document identity and the host's went unnoticed
            // entirely. If this fires, the request arrived but nothing was open under that key.
            const known = documentManager._documents
                ? [...documentManager._documents.keys()]
                : [];
            rpc.sendNotification('log', {
                level: 'warn',
                message:
                    `[host] ${method}: no open document keyed '${params.uri}'. ` +
                    `Open keys: [${known.join(', ')}]`,
            });
            return null;
        }

        const cts = new CancellationTokenSource();
        if (requestId !== undefined) {
            rpc.registerCancelCallback(requestId, () => cts.cancel());
        }

        try {
            const mapped = paramMapper(params, doc);
            return await providerRegistry.dispatchRequest(type, doc, mapped, cts.token);
        } finally {
            if (requestId !== undefined) {
                rpc.unregisterCancelCallback(requestId);
            }
            cts.dispose();
        }
    });
}

// ---------------------------------------------------------------------------
// TreeView request handlers
// ---------------------------------------------------------------------------

rpc.onRequest('treeView/getChildren', async (params) => {
    const view = findInWindows('_treeViews', params.viewId);
    return view ? await view.children(params.element) : [];
});

rpc.onRequest('treeView/getTreeItem', async (params) => {
    const view = findInWindows('_treeViews', params.viewId);
    return view ? await view.item(params.element) : null;
});

/** Runs something the user started by clicking, and reports what goes wrong: nobody waits for it. */
async function runClicked(what, action) {
    try {
        await action();
    } catch (err) {
        rpc.sendNotification('log', { level: 'error', message: `${what}: ${(err && err.message) || err}` });
    }
}

rpc.onNotification('treeView/run', (params) => {
    const view = findInWindows('_treeViews', params.viewId);
    if (view) runClicked(params.viewId, () => view.run(params.element));
});

rpc.onNotification('treeView/didChange', (params) => {
    const view = findInWindows('_treeViews', params.viewId);
    if (view) view.changed(params.kind, params.element, params.visible);
});

rpc.onNotification('statusBar/run', (params) => {
    const item = findInWindows('_statusBarItems', params.id);
    if (item) runClicked(params.id, item.run);
});

// ---------------------------------------------------------------------------
// Web pages
// ---------------------------------------------------------------------------

rpc.onNotification('webview/didReceiveMessage', (params) => {
    const panel = findInWindows('_webviewPanels', params.webviewId);
    if (panel) panel.receive(params.body);
});

rpc.onNotification('webview/didChangeViewState', (params) => {
    const panel = findInWindows('_webviewPanels', params.webviewId);
    if (panel) panel.viewStateChanged(params.active, params.visible);
});

rpc.onNotification('webview/didClose', (params) => {
    const panel = findInWindows('_webviewPanels', params.webviewId);
    if (panel) panel.closed();
});

// ---------------------------------------------------------------------------
// Questions, tasks and debugging
// ---------------------------------------------------------------------------

rpc.onRequest('window/validateInput', params => validateInput(params.questionId, params.value));

rpc.onNotification('tasks/didEnd', (params) => {
    for (const api of allFacades()) api.tasks._onTaskEnded(params.executionId, params.exitCode);
});

rpc.onNotification('debug/didStart', (params) => {
    for (const api of allFacades()) api.debug._onSessionStarted(params.session);
});

rpc.onNotification('debug/didStop', (params) => {
    for (const api of allFacades()) api.debug._onSessionTerminated(params.session);
});

// ---------------------------------------------------------------------------
// RPC Notification Handlers (IDE → Host)
// ---------------------------------------------------------------------------

rpc.onNotification('textDocument/didOpen', (params) => {
    documentManager.openDocument(
        Uri.parse(params.uri),
        params.languageId,
        params.version,
        params.text
    );
});

rpc.onNotification('textDocument/didChange', (params) => {
    documentManager.changeDocument(params.uri, params.version, params.text);
});

rpc.onNotification('textDocument/didClose', (params) => {
    documentManager.closeDocument(params.uri);
});

rpc.onNotification('textDocument/didSave', (params) => {
    documentManager.saveDocument(params.uri, params.text);
});

rpc.onNotification('workspace/didChangeConfiguration', (params) => {
    globalConfig = params.settings;
    for (const api of allFacades()) api.workspace._pushConfiguration(params.settings);
});

rpc.onNotification('workspace/didChangeWorkspaceFolders', (params) => {
    if (params.added) {
        workspaceFolders = workspaceFolders.concat(params.added);
    }
    if (params.removed) {
        const removedUris = new Set((params.removed || []).map(f => f.uri || f));
        workspaceFolders = workspaceFolders.filter(f => !removedUris.has(f.uri || f));
    }
    for (const api of allFacades()) api.workspace._setWorkspaceFolders(workspaceFolders);
});

rpc.onNotification('activeEditor/didChange', (params) => {
    const document = params.uri ? documentManager.getDocument(params.uri) : undefined;
    activeEditor = document ? { document, selection: params.selection } : null;
    for (const api of allFacades()) api.window._setActiveEditor(document, params.selection);
});

rpc.onNotification('activeEditor/didChangeSelection', (params) => {
    if (!activeEditor || activeEditor.document !== documentManager.getDocument(params.uri)) return;
    activeEditor.selection = params.selection;
    for (const api of allFacades()) api.window._setSelection(params.selection);
});

// ---------------------------------------------------------------------------
// Start the RPC reader and announce readiness
// ---------------------------------------------------------------------------

// The address of the pages has to be known first: an extension may ask for it while it starts.
webviewServer.start().then(() => {
    // Node ends the process for an error nobody catches, and with it every other extension. It is one extension's mistake.
    const survive = kind => error => {
        if (error && error.code === 'EPIPE') process.exit(1); // the IDE is gone
        console.error(`An extension has an ${kind}: ${(error && error.stack) || error}`);
    };
    process.on('unhandledRejection', survive('unhandled rejection'));
    process.on('uncaughtException', survive('uncaught error'));

    rpc.startReading();

    rpc.sendNotification('log', { level: 'info', message: 'Extension host started' });
    rpc.sendNotification('ready', {});
});
