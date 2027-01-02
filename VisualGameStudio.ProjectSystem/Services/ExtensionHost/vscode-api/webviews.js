'use strict';

const { EventEmitter } = require('./event');
const { server } = require('../webview-server');
const Uri = require('../utils/uri');

let _nextWebviewId = 1;

/**
 * Creates the web page panels of one extension.
 *
 * @param {object} rpc
 * @param {string} extensionId
 * @param {{ extensionPath: string, workspaceRoots: () => string[], executeCommand: Function }} context
 */
function createWebviews(rpc, extensionId, context) {
    /** @type {Map<string, object>} webviewId -> what the IDE's messages are passed to */
    const _panels = new Map();

    function _createWebviewPanel(viewType, title, showOptions, initialOptions) {
        const webviewId = `${extensionId}-webview-${_nextWebviewId++}`;
        const column = typeof showOptions === 'number' ? showOptions : (showOptions && showOptions.viewColumn) || 1;
        const preserveFocus = !!(showOptions && showOptions.preserveFocus);

        const _onDidDispose = new EventEmitter();
        const _onDidChangeViewState = new EventEmitter();
        const _onDidReceiveMessage = new EventEmitter();

        let _options = initialOptions || {};
        let _html = '';
        let _title = title || '';
        let _active = !preserveFocus;
        let _visible = true;
        let _iconPath;
        let _disposed = false;

        if (_options.retainContextWhenHidden) {
            rpc.sendNotification('log', {
                level: 'warn',
                message: `${extensionId}: the page '${_title}' starts again when its tab is shown again (retainContextWhenHidden is not supported)`,
            });
        }

        const page = server.addPage(() => {
            const roots = _options.localResourceRoots;
            return roots ? roots.map(root => root.fsPath) : [context.extensionPath, ...context.workspaceRoots()];
        });

        rpc.sendNotification('webview/create', { webviewId, viewType, title: _title, preserveFocus, extensionId });

        const _checkOpen = () => { if (_disposed) throw new Error('Webview is disposed'); };

        const webview = {
            get html() { return _html; },
            set html(value) {
                _checkOpen();
                _html = value;
                rpc.sendNotification('webview/setHtml', { webviewId, html: String(value), address: page.setHtml(value) });
            },
            postMessage(message) {
                if (_disposed) return Promise.resolve(false);
                return rpc.sendRequest('webview/postMessage', {
                    webviewId, message: JSON.stringify(message === undefined ? null : message),
                });
            },
            onDidReceiveMessage: _onDidReceiveMessage.event,
            get options() { return _options; },
            set options(value) { _checkOpen(); _options = value || {}; },
            get cspSource() { return server.origin; },
            asWebviewUri(resource) {
                // A web address needs no help; only local files do.
                if (!server.origin || resource.scheme !== 'file') return resource;
                return Uri.parse(page.addressOf(resource.fsPath))
                    .with({ query: resource.query, fragment: resource.fragment });
            },
        };

        function _close() {
            if (_disposed) return;
            _disposed = true;
            _active = _visible = false;
            _panels.delete(webviewId);
            page.remove();
            _onDidDispose.fire();
            _onDidDispose.dispose();
            _onDidChangeViewState.dispose();
            _onDidReceiveMessage.dispose();
        }

        const panel = {
            get viewType() { return viewType; },
            get title() { return _title; },
            set title(value) {
                _checkOpen();
                _title = value;
                rpc.sendNotification('webview/setTitle', { webviewId, title: String(value) });
            },
            get iconPath() { return _iconPath; },
            set iconPath(value) { _iconPath = value; },
            get webview() { return webview; },
            get options() { return _options; },
            get active() { return _active; },
            get visible() { return _visible; },
            get viewColumn() { return column; },

            onDidDispose: _onDidDispose.event,
            onDidChangeViewState: _onDidChangeViewState.event,

            reveal(_viewColumn, keepFocus) {
                _checkOpen();
                rpc.sendNotification('webview/reveal', { webviewId, preserveFocus: !!keepFocus });
            },
            dispose() {
                if (_disposed) return;
                rpc.sendNotification('webview/dispose', { webviewId });
                _close();
            },
        };

        /** A `command:` link, which a page may use only when its extension said so. */
        function _runLink(href) {
            const match = String(href).match(/^command:([^?]+)(?:\?(.*))?$/i);
            const allowed = _options.enableCommandUris;
            if (!match || !(allowed === true || (Array.isArray(allowed) && allowed.includes(match[1])))) return;
            let args = [];
            try {
                if (match[2]) args = JSON.parse(decodeURIComponent(match[2]));
            } catch (_) { /* as VS Code does: run it without arguments */ }
            Promise.resolve(context.executeCommand(match[1], ...(Array.isArray(args) ? args : [args])))
                .catch(err => rpc.sendNotification('log', { level: 'error', message: `${match[1]}: ${err.message}` }));
        }

        _panels.set(webviewId, {
            /** The page sent something: the text is the envelope made by the page script in webview-server.js. */
            receive(body) {
                let envelope;
                try { envelope = JSON.parse(body); } catch (_) { return; }
                if (!envelope) return;
                if (envelope.kind === 'message') _onDidReceiveMessage.fire(envelope.message);
                else if (envelope.kind === 'state') page.setState(envelope.state);
                else if (envelope.kind === 'command') _runLink(envelope.href);
            },
            viewStateChanged(active, visible) {
                if (active === _active && visible === _visible) return;
                _active = active;
                _visible = visible;
                _onDidChangeViewState.fire({ webviewPanel: panel });
            },
            closed: _close,
            dispose: panel.dispose,
        });

        return panel;
    }

    return { panels: _panels, createWebviewPanel: _createWebviewPanel };
}

module.exports = { createWebviews };
