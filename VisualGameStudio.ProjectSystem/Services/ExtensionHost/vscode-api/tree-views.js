'use strict';

const { Disposable, EventEmitter } = require('./event');

/**
 * Creates the tree views of one extension.
 *
 * The IDE cannot hold an extension's own elements, so each gets a handle: a string that stays the same when the
 * tree is loaded again, which keeps rows open and selected across a refresh.
 *
 * @param {object} rpc
 * @param {string} extensionId
 * @param {{ viewNames: Object<string, string>, executeCommand: Function }} context
 */
function createTreeViews(rpc, extensionId, context) {
    /** @type {Map<string, object>} viewId -> what the IDE's messages are passed to */
    const _views = new Map();

    function _createTreeView(viewId, options) {
        if (!options || !options.treeDataProvider) throw new Error('Options with treeDataProvider is mandatory');
        const provider = options.treeDataProvider;

        const _onDidExpandElement = new EventEmitter();
        const _onDidCollapseElement = new EventEmitter();
        const _onDidChangeSelection = new EventEmitter();
        const _onDidChangeVisibility = new EventEmitter();
        const _onDidChangeCheckboxState = new EventEmitter();

        /** @type {Map<string, any>} handle -> element */
        const _elements = new Map();
        /** @type {Map<any, string>} element -> handle */
        const _handles = new Map();
        /** @type {Map<string, object>} handle -> the last TreeItem sent for it */
        const _items = new Map();

        let _visible = false;
        let _title = context.viewNames[viewId] || viewId;
        let _description = '';
        let _message = '';
        let _badge;
        let _selection = [];
        let _disposed = false;

        rpc.sendNotification('treeView/create', { viewId, title: _title, extensionId });

        const _update = () => rpc.sendNotification('treeView/update', {
            viewId, title: _title, description: String(_description || ''), message: String(_message || ''),
        });

        function _labelOf(item) {
            if (item.label && typeof item.label === 'object') return item.label.label || '';
            if (item.label) return String(item.label);
            return item.resourceUri ? item.resourceUri.path.split('/').pop() : '';
        }

        function _handleOf(element, item, parentHandle, taken) {
            if (item.id) return `id:${item.id}`;
            const label = _labelOf(item);
            for (let n = 0; ; n++) {
                const handle = `${parentHandle || ''}/${n}:${label}`;
                if (!taken.has(handle)) return handle;
            }
        }

        function _remember(handle, element, item) {
            const before = _elements.get(handle);
            if (before !== undefined && before !== element) _handles.delete(before);
            _elements.set(handle, element);
            _handles.set(element, handle);
            _items.set(handle, item);
        }

        const _text = value => typeof value === 'string' ? value : (value && value.value) || '';

        /** A file for an image, a name for one of VS Code's own icons. */
        function _iconOf(item) {
            let icon = item.iconPath;
            if (!icon) return {};
            if (icon.dark || icon.light) icon = icon.dark || icon.light;
            if (typeof icon === 'string') return { iconPath: icon };
            if (icon.scheme) return { iconPath: icon.fsPath };
            return icon.id ? { themeIcon: icon.id } : {};
        }

        function _describe(handle, item) {
            return {
                id: handle,
                label: _labelOf(item),
                description: typeof item.description === 'string' ? item.description : '',
                tooltip: _text(item.tooltip),
                collapsibleState: item.collapsibleState || 0,
                hasCommand: !!item.command,
                contextValue: item.contextValue || '',
                ..._iconOf(item),
            };
        }

        async function _children(parentHandle) {
            const parent = parentHandle ? _elements.get(parentHandle) : undefined;
            if (parentHandle && parent === undefined) return [];

            const elements = (await provider.getChildren(parent)) || [];
            const rows = [];
            const taken = new Set();
            for (const element of elements) {
                const item = await provider.getTreeItem(element);
                if (!item) continue;
                const handle = _handleOf(element, item, parentHandle, taken);
                taken.add(handle);
                _remember(handle, element, item);
                rows.push(_describe(handle, item));
            }
            return rows;
        }

        const _changes = provider.onDidChangeTreeData && provider.onDidChangeTreeData(changed => {
            // Nothing, or a list, or one element. One that was never shown has nothing to refresh.
            const list = changed === undefined || changed === null ? [undefined] : [].concat(changed);
            if (list.includes(undefined) || list.includes(null)) {
                rpc.sendNotification('treeView/refresh', { viewId });
                return;
            }
            for (const element of list) {
                const handle = _handles.get(element);
                if (handle) rpc.sendNotification('treeView/refresh', { viewId, element: handle });
            }
        });

        const treeView = {
            get visible() { return _visible; },
            get selection() { return _selection; },
            get title() { return _title; },
            set title(v) { _title = v; _update(); },
            get description() { return _description; },
            set description(v) { _description = v; _update(); },
            get message() { return _message; },
            set message(v) { _message = v; _update(); },
            get badge() { return _badge; },
            set badge(v) { _badge = v; },

            onDidExpandElement: _onDidExpandElement.event,
            onDidCollapseElement: _onDidCollapseElement.event,
            onDidChangeSelection: _onDidChangeSelection.event,
            onDidChangeVisibility: _onDidChangeVisibility.event,
            onDidChangeCheckboxState: _onDidChangeCheckboxState.event,

            async reveal(element, revealOptions) {
                if (typeof provider.getParent !== 'function') {
                    throw new Error(`Required registered TreeDataProvider to implement 'getParent' method to access 'reveal' method`);
                }
                const chain = [];
                for (let e = element; e !== undefined && e !== null; e = await provider.getParent(e)) chain.unshift(e);

                // Load each level on the way down, so that every row has its handle.
                const handles = [];
                for (const step of chain) {
                    const parentHandle = handles[handles.length - 1];
                    await _children(parentHandle);
                    handles.push(_handles.get(step) ||
                        _handleOf(step, await provider.getTreeItem(step), parentHandle, new Set()));
                }
                const wanted = revealOptions || {};
                await rpc.sendRequest('treeView/reveal', {
                    viewId,
                    path: handles,
                    select: wanted.select !== false,
                    focus: !!wanted.focus,
                    expand: !!wanted.expand,
                });
            },
            dispose() {
                if (_disposed) return;
                _disposed = true;
                rpc.sendNotification('treeView/dispose', { viewId });
                if (_changes) _changes.dispose();
                _onDidExpandElement.dispose();
                _onDidCollapseElement.dispose();
                _onDidChangeSelection.dispose();
                _onDidChangeVisibility.dispose();
                _onDidChangeCheckboxState.dispose();
                _views.delete(viewId);
            },
        };

        _views.set(viewId, {
            children: _children,
            dispose: treeView.dispose,
            async item(handle) {
                const element = _elements.get(handle);
                if (element === undefined) return null;
                const item = await provider.getTreeItem(element);
                _items.set(handle, item);
                return _describe(handle, item);
            },
            /** Runs the command of a row the user clicked, with the extension's own objects as its arguments. */
            run(handle) {
                const command = (_items.get(handle) || {}).command;
                return command ? context.executeCommand(command.command, ...(command.arguments || [])) : undefined;
            },
            changed(kind, handle, visible) {
                const element = _elements.get(handle);
                if (kind === 'visibility') {
                    if (_visible === visible) return;
                    _visible = visible;
                    _onDidChangeVisibility.fire({ visible });
                } else if (kind === 'select') {
                    _selection = element === undefined ? [] : [element];
                    _onDidChangeSelection.fire({ selection: _selection });
                } else if (element !== undefined) {
                    (kind === 'expand' ? _onDidExpandElement : _onDidCollapseElement).fire({ element });
                }
            },
        });
        return treeView;
    }

    return {
        views: _views,
        createTreeView: _createTreeView,
        registerTreeDataProvider(viewId, treeDataProvider) {
            const view = _createTreeView(viewId, { treeDataProvider });
            return new Disposable(() => view.dispose());
        },
    };
}

module.exports = { createTreeViews };
