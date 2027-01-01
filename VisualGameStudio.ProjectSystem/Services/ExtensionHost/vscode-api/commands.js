'use strict';

const { Disposable } = require('./event');
const { EditBuilder } = require('./text-editor');

/** Map<command, { callback, extensionId }>: of every extension, because any of them may run another's command */
const registered = new Map();

/** Runs a command an extension registered. Rejects with 'Command not found:' when none did. */
async function runRegistered(command, args) {
    const found = registered.get(command);
    if (!found) throw new Error(`Command not found: ${command}`);
    return found.callback(...(args || []));
}

/**
 * Creates the vscode.commands namespace API.
 *
 * @param {object} rpc   - JSON-RPC module with sendRequest / sendNotification.
 * @param {string} extensionId - The owning extension identifier.
 * @param {{ window: object, workspace: object, env: object, parseUri: Function }} api - The extension's other namespaces, filled in once they exist.
 * @returns {object} commands namespace
 */
function createCommandsApi(rpc, extensionId, api) {
    /** VS Code's own commands that need something only this side has. */
    const builtIn = {
        // It switches menu items on and off by a condition the IDE's menus do not have.
        setContext: () => undefined,
        'vscode.open': (target, options) => {
            const uri = api.parseUri(target);
            return uri.scheme === 'file' ? api.window.showTextDocument(uri, options) : api.env.openExternal(uri);
        },
    };

    return {
        /**
         * Register a command that can be invoked via executeCommand.
         * @param {string} command   - Unique command identifier.
         * @param {Function} callback - Handler function.
         * @param {*} [thisArg]      - The `this` context for the callback.
         * @returns {Disposable}
         */
        registerCommand(command, callback, thisArg) {
            const entry = { callback: thisArg ? callback.bind(thisArg) : callback, extensionId };
            registered.set(command, entry);
            rpc.sendNotification('registerCommand', { command, extensionId });
            return new Disposable(() => {
                // Only its own: a newer version of the extension may have taken the name by now.
                if (registered.get(command) !== entry) return;
                registered.delete(command);
                rpc.sendNotification('unregisterCommand', { command, extensionId });
            });
        },

        /**
         * Register a text-editor command.  The active editor and an edit-builder
         * are passed as the first two arguments when the command is invoked.
         * @param {string} command
         * @param {Function} callback - (editor, edit, ...args) => any
         * @param {*} [thisArg]
         * @returns {Disposable}
         */
        registerTextEditorCommand(command, callback, thisArg) {
            return this.registerCommand(command, async (...args) => {
                const editor = api.window.activeTextEditor;
                if (!editor) return;
                const builder = new EditBuilder(editor.document.uri);
                await callback.call(thisArg, editor, builder, ...args);
                if (!builder.isEmpty) await api.workspace.applyEdit(builder.workspaceEdit);
            });
        },

        /**
         * Execute a command by identifier.  Local commands are preferred;
         * if not found the request is forwarded to the IDE host.
         * @param {string} command
         * @param  {...any} args
         * @returns {Promise<any>}
         */
        async executeCommand(command, ...args) {
            if (registered.has(command)) return runRegistered(command, args);
            if (Object.prototype.hasOwnProperty.call(builtIn, command)) return builtIn[command](...args);
            return rpc.sendRequest('executeCommand', { command, args });
        },

        /**
         * Retrieve the list of all available commands.
         * @param {boolean} [filterInternal] - When true, commands starting with '_' are excluded.
         * @returns {Promise<string[]>}
         */
        async getCommands(filterInternal) {
            const own = [...registered.keys(), ...Object.keys(builtIn)];
            const ide = await rpc.sendRequest('getCommands', { filterInternal: !!filterInternal });
            const all = [...new Set([...own, ...(ide || [])])];
            return filterInternal ? all.filter(c => !c.startsWith('_')) : all;
        },
    };
}

module.exports = { createCommandsApi, runRegistered };
