'use strict';

const { CancellationTokenSource, Disposable, EventEmitter } = require('./event');
const { createDialogs } = require('./dialogs');
const { createTextEditor } = require('./text-editor');
const { createTreeViews } = require('./tree-views');
const { createWebviews } = require('./webviews');

let _nextChannelId = 1;
let _nextStatusBarId = 1;
let _nextTerminalId = 1;
let _nextProgressId = 1;
let _nextDecorationId = 1;

/**
 * Creates the vscode.window namespace API.
 *
 * @param {object} rpc         - JSON-RPC module with sendRequest / sendNotification.
 * @param {string} extensionId - The owning extension identifier.
 * @param {{ extensionPath: string, viewNames: Object<string, string>, commands: object, workspace: object }} context
 * @returns {object} window namespace
 */
function createWindowApi(rpc, extensionId, context) {
    const executeCommand = (command, ...args) => context.commands.executeCommand(command, ...args);
    const _dialogs = createDialogs(rpc, extensionId);
    const _trees = createTreeViews(rpc, extensionId, { viewNames: context.viewNames, executeCommand });
    const _webviews = createWebviews(rpc, extensionId, {
        extensionPath: context.extensionPath,
        workspaceRoots: () => (context.workspace.workspaceFolders || []).map(folder => folder.uri.fsPath),
        executeCommand,
    });

    // -----------------------------------------------------------------
    // Text editor state
    // -----------------------------------------------------------------

    let _activeTextEditor = undefined;
    let _visibleTextEditors = [];

    const _onDidChangeActiveTextEditor = new EventEmitter();
    const _onDidChangeVisibleTextEditors = new EventEmitter();
    const _onDidChangeTextEditorSelection = new EventEmitter();
    const _onDidChangeTextEditorVisibleRanges = new EventEmitter();

    const _makeTextEditor = (document, selection) => createTextEditor(document, selection, {
        applyEdit: edit => context.workspace.applyEdit(edit),
        select: (uri, range) => rpc.sendRequest('window/showTextDocument', {
            uri: uri.toString(), options: _documentOptions({ selection: range, preserveFocus: true }), extensionId,
        }).catch(() => { }),
    });

    /** The parts of TextDocumentShowOptions the IDE can honour. */
    function _documentOptions(options) {
        const selection = options.selection;
        const anchor = selection && (selection.anchor || selection.start);
        const active = selection && (selection.active || selection.end);
        return {
            preserveFocus: !!options.preserveFocus,
            selection: anchor && active ? {
                anchorLine: anchor.line, anchorCharacter: anchor.character,
                activeLine: active.line, activeCharacter: active.character,
            } : null,
        };
    }

    async function _showTextDocument(documentOrUri, columnOrOptions, preserveFocus) {
        const document = documentOrUri.uri ? documentOrUri : await context.workspace.openTextDocument(documentOrUri);
        const options = columnOrOptions && typeof columnOrOptions === 'object' ? columnOrOptions : { preserveFocus };
        const shown = await rpc.sendRequest('window/showTextDocument', {
            uri: document.uri.toString(), options: _documentOptions(options), extensionId,
        });
        if (!shown) throw new Error(`Could not open the editor for ${document.uri}`);
        return _makeTextEditor(document, options.selection);
    }

    // -----------------------------------------------------------------
    // Terminal events
    // -----------------------------------------------------------------

    const _onDidOpenTerminal = new EventEmitter();
    const _onDidCloseTerminal = new EventEmitter();

    // -----------------------------------------------------------------
    // Message dialogs
    // -----------------------------------------------------------------

    function _showMessage(type, message, ...optionsOrItems) {
        let options = {};
        let items = optionsOrItems;
        if (optionsOrItems.length > 0 && optionsOrItems[0] !== null &&
            typeof optionsOrItems[0] === 'object' && !Array.isArray(optionsOrItems[0]) &&
            typeof optionsOrItems[0].title === 'undefined' && !('isCloseAffordance' in optionsOrItems[0])) {
            // First arg looks like MessageOptions (has modal property, no title)
            if ('modal' in optionsOrItems[0] || 'detail' in optionsOrItems[0]) {
                options = optionsOrItems[0];
                items = optionsOrItems.slice(1);
            }
        }
        // Flatten if items is nested array
        if (items.length === 1 && Array.isArray(items[0])) {
            items = items[0];
        }
        items = items.filter(item => item !== undefined && item !== null);
        const normalizedItems = items.map(item =>
            typeof item === 'string' ? { title: item } : item
        );
        return rpc.sendRequest('window/showMessage', {
            type,
            message: String(message),
            options,
            items: normalizedItems,
            extensionId,
        }).then(title => {
            // The IDE answers with a title; the extension compares against the item it passed.
            const at = normalizedItems.findIndex(item => item.title === title);
            return at < 0 ? undefined : items[at];
        });
    }

    // -----------------------------------------------------------------
    // Output channels
    // -----------------------------------------------------------------

    function _createOutputChannel(name, options) {
        const channelId = `${extensionId}-output-${_nextChannelId++}`;
        const isLog = !!(options && options.log);

        rpc.sendNotification('outputChannel/create', { channelId, name, extensionId, log: isLog });

        const channel = {
            get name() { return name; },

            append(text) {
                rpc.sendNotification('outputChannel/append', { channelId, text });
            },
            appendLine(text) {
                rpc.sendNotification('outputChannel/append', { channelId, text: text + '\n' });
            },
            clear() {
                rpc.sendNotification('outputChannel/clear', { channelId });
            },
            show(preserveFocus) {
                rpc.sendNotification('outputChannel/show', { channelId, preserveFocus: !!preserveFocus });
            },
            hide() {
                rpc.sendNotification('outputChannel/hide', { channelId });
            },
            replace(text) {
                rpc.sendNotification('outputChannel/clear', { channelId });
                rpc.sendNotification('outputChannel/append', { channelId, text });
            },
            dispose() {
                rpc.sendNotification('outputChannel/dispose', { channelId });
            },
        };

        if (isLog) {
            const _logLevel = (level, args) => {
                const text = args.map(a => typeof a === 'string' ? a : JSON.stringify(a)).join(' ');
                channel.appendLine(`[${level}] ${text}`);
            };
            channel.trace = (...args) => _logLevel('trace', args);
            channel.debug = (...args) => _logLevel('debug', args);
            channel.info = (...args) => _logLevel('info', args);
            channel.warn = (...args) => _logLevel('warn', args);
            channel.error = (...args) => _logLevel('error', args);
        }

        return channel;
    }

    // -----------------------------------------------------------------
    // Status bar
    // -----------------------------------------------------------------

    /** @type {Map<string, { run: Function, dispose: Function }>} */
    const _statusBarItems = new Map();

    function _createStatusBarItem(alignmentOrId, priorityOrAlignment, priority) {
        let id, alignment, prio;

        if (typeof alignmentOrId === 'string') {
            // New signature: (id, alignment, priority)
            id = alignmentOrId;
            alignment = priorityOrAlignment || 1; // Left=1, Right=2
            prio = priority || 0;
        } else {
            // Old signature: (alignment, priority)
            id = `${extensionId}-statusbar-${_nextStatusBarId++}`;
            alignment = alignmentOrId || 1;
            prio = priorityOrAlignment || 0;
        }

        let _text = '';
        let _tooltip = '';
        let _color = undefined;
        let _backgroundColor = undefined;
        let _command = undefined;
        let _name = '';
        let _accessibilityInformation = undefined;
        let _visible = false;

        /** A plain string for the IDE: a tooltip can be Markdown, a colour can be a theme colour, a command an object. */
        const _plain = value => {
            if (value === undefined || value === null) return null;
            return String(typeof value === 'object' ? value.value || value.id || value.command || value.label || '' : value);
        };

        /** The IDE takes a 32-bit number; extensions use the largest there are to be first or last. */
        const _wholeNumber = value => Math.trunc(Math.max(-2147483648, Math.min(2147483647, Number(value) || 0)));

        function _update() {
            if (!_visible) return;
            rpc.sendNotification('statusBar/update', {
                id, text: _plain(_text), tooltip: _plain(_tooltip), color: _plain(_color),
                backgroundColor: _plain(_backgroundColor), command: _plain(_command),
                alignment, priority: _wholeNumber(prio), name: _plain(_name),
                accessibilityInformation: _plain(_accessibilityInformation),
                extensionId,
            });
        }

        /** What a click on the item does */
        function _run() {
            const command = typeof _command === 'string' ? { command: _command } : _command;
            return command ? executeCommand(command.command, ...(command.arguments || [])) : undefined;
        }

        const item = {
            get id() { return id; },
            get alignment() { return alignment; },
            get priority() { return prio; },

            get text() { return _text; },
            set text(v) { _text = v; _update(); },

            get tooltip() { return _tooltip; },
            set tooltip(v) { _tooltip = v; _update(); },

            get color() { return _color; },
            set color(v) { _color = v; _update(); },

            get backgroundColor() { return _backgroundColor; },
            set backgroundColor(v) { _backgroundColor = v; _update(); },

            get command() { return _command; },
            set command(v) { _command = v; _update(); },

            get name() { return _name; },
            set name(v) { _name = v; _update(); },

            get accessibilityInformation() { return _accessibilityInformation; },
            set accessibilityInformation(v) { _accessibilityInformation = v; _update(); },

            show() {
                _visible = true;
                _update();
            },
            hide() {
                _visible = false;
                rpc.sendNotification('statusBar/update', {
                    id, visible: false, extensionId,
                });
            },
            dispose() {
                _visible = false;
                _statusBarItems.delete(id);
                rpc.sendNotification('statusBar/dispose', { id, extensionId });
            },
        };

        _statusBarItems.set(id, { run: _run, dispose: item.dispose });
        return item;
    }

    function _setStatusBarMessage(text, timeoutOrThenable) {
        const item = _createStatusBarItem(1, -1000);
        item.text = text;
        item.show();

        const dispose = () => item.dispose();

        if (typeof timeoutOrThenable === 'number') {
            setTimeout(dispose, timeoutOrThenable);
        } else if (timeoutOrThenable && typeof timeoutOrThenable.then === 'function') {
            timeoutOrThenable.then(dispose, dispose);
        }

        return new Disposable(dispose);
    }

    // -----------------------------------------------------------------
    // Progress
    // -----------------------------------------------------------------

    function _withProgress(options, task) {
        const progressId = `${extensionId}-progress-${_nextProgressId++}`;
        rpc.sendNotification('window/withProgress', {
            progressId,
            title: options.title || '',
            location: options.location,
            cancellable: !!options.cancellable,
            extensionId,
        });

        const progress = {
            report(value) {
                rpc.sendNotification('window/progressReport', {
                    progressId,
                    message: value.message,
                    increment: value.increment,
                });
            },
        };

        const source = new CancellationTokenSource();
        const finished = () => {
            source.dispose();
            rpc.sendNotification('window/progressEnd', { progressId });
        };

        return Promise.resolve().then(() => task(progress, source.token)).then(
            result => { finished(); return result; },
            err => { finished(); throw err; }
        );
    }

    // -----------------------------------------------------------------
    // Terminal
    // -----------------------------------------------------------------

    function _createTerminal(nameOrOptions) {
        const terminalId = `${extensionId}-terminal-${_nextTerminalId++}`;
        let name, shellPath, shellArgs, cwd, env;

        if (typeof nameOrOptions === 'string') {
            name = nameOrOptions;
        } else if (nameOrOptions && typeof nameOrOptions === 'object') {
            name = nameOrOptions.name;
            shellPath = nameOrOptions.shellPath;
            shellArgs = nameOrOptions.shellArgs;
            cwd = nameOrOptions.cwd;
            env = nameOrOptions.env;
        } else {
            name = 'Terminal';
        }

        rpc.sendNotification('terminal/create', {
            terminalId, name, shellPath, shellArgs, cwd, env, extensionId,
        });

        const terminal = {
            get name() { return name; },
            sendText(text, addNewLine) {
                rpc.sendNotification('terminal/sendText', {
                    terminalId, text, addNewLine: addNewLine !== false,
                });
            },
            show(preserveFocus) {
                rpc.sendNotification('terminal/show', { terminalId, preserveFocus: !!preserveFocus });
            },
            dispose() {
                rpc.sendNotification('terminal/dispose', { terminalId });
            },
        };

        _onDidOpenTerminal.fire(terminal);
        return terminal;
    }

    // -----------------------------------------------------------------
    // Sidebar web views: accepted, but the IDE has no sidebar to show them in yet
    // -----------------------------------------------------------------

    function _registerWebviewViewProvider(viewId) {
        rpc.sendNotification('log', {
            level: 'warn', message: `${extensionId}: the sidebar page '${viewId}' is not supported and will not be shown`,
        });
        return new Disposable(() => { });
    }

    // -----------------------------------------------------------------
    // Public API
    // -----------------------------------------------------------------

    return {
        // Message dialogs
        showInformationMessage(message, ...optionsOrItems) {
            return _showMessage('info', message, ...optionsOrItems);
        },
        showWarningMessage(message, ...optionsOrItems) {
            return _showMessage('warning', message, ...optionsOrItems);
        },
        showErrorMessage(message, ...optionsOrItems) {
            return _showMessage('error', message, ...optionsOrItems);
        },

        // Pickers
        showQuickPick: _dialogs.showQuickPick,
        showInputBox: _dialogs.showInputBox,
        showOpenDialog: _dialogs.showOpenDialog,
        showSaveDialog: _dialogs.showSaveDialog,
        showWorkspaceFolderPick: options => _dialogs.showWorkspaceFolderPick(context.workspace.workspaceFolders, options),

        // Output channels
        createOutputChannel: _createOutputChannel,

        // Status bar
        createStatusBarItem: _createStatusBarItem,
        setStatusBarMessage: _setStatusBarMessage,

        // Text editors
        get activeTextEditor() { return _activeTextEditor; },
        get visibleTextEditors() { return _visibleTextEditors.slice(); },
        onDidChangeActiveTextEditor: _onDidChangeActiveTextEditor.event,
        onDidChangeVisibleTextEditors: _onDidChangeVisibleTextEditors.event,
        onDidChangeTextEditorSelection: _onDidChangeTextEditorSelection.event,
        onDidChangeTextEditorVisibleRanges: _onDidChangeTextEditorVisibleRanges.event,

        showTextDocument: _showTextDocument,
        createTextEditorDecorationType() {
            return { key: `${extensionId}-decoration-${_nextDecorationId++}`, dispose() { } };
        },

        // TreeView
        createTreeView: _trees.createTreeView,
        registerTreeDataProvider: _trees.registerTreeDataProvider,

        // WebView
        createWebviewPanel: _webviews.createWebviewPanel,
        registerWebviewViewProvider: _registerWebviewViewProvider,

        // Progress
        withProgress: _withProgress,

        // Terminal
        createTerminal: _createTerminal,
        onDidOpenTerminal: _onDidOpenTerminal.event,
        onDidCloseTerminal: _onDidCloseTerminal.event,

        // -----------------------------------------------------------------
        // Internal state methods (called by main.js)
        // -----------------------------------------------------------------

        _treeViews: _trees.views,
        _webviewPanels: _webviews.panels,
        _statusBarItems,

        /** The extension stops: takes everything of it off the screen that it has not taken away itself. */
        _disposeAll() {
            for (const list of [_webviews.panels, _trees.views, _statusBarItems]) {
                for (const shown of [...list.values()]) {
                    try { shown.dispose(); } catch (_) { /* a listener of the extension; the rest still has to go */ }
                }
            }
        },

        /** The IDE has another document in front, or none. */
        _setActiveEditor(document, selection) {
            const before = _activeTextEditor;
            _activeTextEditor = document ? _makeTextEditor(document, selection) : undefined;
            _visibleTextEditors = _activeTextEditor ? [_activeTextEditor] : [];
            if (!before && !_activeTextEditor) return;
            _onDidChangeActiveTextEditor.fire(_activeTextEditor);
            _onDidChangeVisibleTextEditors.fire(_visibleTextEditors);
        },

        /** The caret or the selection moved in the document that is in front. */
        _setSelection(selection) {
            if (!_activeTextEditor) return;
            _activeTextEditor._selectionMoved(selection);
            _onDidChangeTextEditorSelection.fire({
                textEditor: _activeTextEditor, selections: _activeTextEditor.selections, kind: undefined,
            });
        },

        // Tab groups API — minimal stub for extensions that check open tabs
        tabGroups: {
            all: [],
            activeTabGroup: { tabs: [], isActive: true, viewColumn: 1 },
            onDidChangeTabGroups: _onDidChangeActiveTextEditor.event,
            onDidChangeTabs: _onDidChangeActiveTextEditor.event,
            close: () => Promise.resolve(true),
        },
    };
}

module.exports = { createWindowApi };
