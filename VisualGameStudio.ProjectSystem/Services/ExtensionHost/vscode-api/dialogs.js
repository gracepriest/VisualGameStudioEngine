'use strict';

const Uri = require('../utils/uri');

let _nextQuestionId = 1;

/** Map<questionId, Function>: the checks of the input boxes that are open */
const _validators = new Map();

/** The IDE asks whether the text in an input box will do. Answers the problem with it, or null. */
async function validateInput(questionId, value) {
    const validate = _validators.get(questionId);
    const problem = validate ? await validate(value) : undefined;
    return (problem && typeof problem === 'object' ? problem.message : problem) || null;
}

/** Creates the pickers, input boxes and file dialogs of vscode.window. */
function createDialogs(rpc, extensionId) {

    /** Sends a question the extension may take back through a cancellation token. */
    async function _ask(method, params, token) {
        if (token && token.isCancellationRequested) return null;
        const questionId = `question-${_nextQuestionId++}`;
        const withdrawn = token && token.onCancellationRequested(
            () => rpc.sendNotification('window/withdrawQuestion', { questionId }));
        if (params.validate) _validators.set(questionId, params.validate);
        try {
            return await rpc.sendRequest(method, {
                questionId, options: params.options, hasValidation: !!params.validate, extensionId,
            });
        } finally {
            _validators.delete(questionId);
            if (withdrawn) withdrawn.dispose();
        }
    }

    const _string = value => value === undefined || value === null ? '' : String(value);

    async function _showQuickPick(itemsOrPromise, options, token) {
        const items = [...((await itemsOrPromise) || [])];
        const settings = options || {};
        // Only what the list shows crosses over. The answer is the places picked, and the extension gets its own items back.
        const picked = await _ask('window/showQuickPick', {
            options: {
                title: _string(settings.title),
                placeHolder: _string(settings.placeHolder),
                canPickMany: !!settings.canPickMany,
                matchOnDescription: !!settings.matchOnDescription,
                matchOnDetail: !!settings.matchOnDetail,
                items: items.map(item => typeof item === 'string' ? { label: item } : {
                    label: _string(item.label),
                    description: _string(item.description),
                    detail: _string(item.detail),
                    picked: !!item.picked,
                    isSeparator: item.kind === -1,
                }),
            },
        }, token);
        if (!picked) return undefined;
        const chosen = picked.map(index => items[index]);
        return settings.canPickMany ? chosen : chosen[0];
    }

    async function _showInputBox(options, token) {
        const settings = options || {};
        const answer = await _ask('window/showInputBox', {
            options: {
                title: _string(settings.title),
                prompt: _string(settings.prompt),
                placeHolder: _string(settings.placeHolder),
                value: _string(settings.value),
                password: !!settings.password,
            },
            validate: settings.validateInput,
        }, token);
        return answer === null ? undefined : answer;
    }

    function _fileOptions(options) {
        const settings = options || {};
        return {
            title: _string(settings.title),
            defaultPath: settings.defaultUri ? settings.defaultUri.fsPath : '',
            filters: Object.entries(settings.filters || {}).map(([name, extensions]) => ({ name, extensions })),
            folders: !!settings.canSelectFolders && !settings.canSelectFiles,
            many: !!settings.canSelectMany,
        };
    }

    async function _showOpenDialog(options) {
        const files = await rpc.sendRequest('window/showOpenDialog', { options: _fileOptions(options), extensionId });
        return files && files.length ? files.map(file => Uri.file(file)) : undefined;
    }

    async function _showSaveDialog(options) {
        const file = await rpc.sendRequest('window/showSaveDialog', { options: _fileOptions(options), extensionId });
        return file ? Uri.file(file) : undefined;
    }

    async function _showWorkspaceFolderPick(folders, options) {
        const picked = await _showQuickPick(
            (folders || []).map(folder => ({ label: folder.name, description: folder.uri.fsPath, folder })), options);
        return picked && picked.folder;
    }

    return {
        showQuickPick: _showQuickPick,
        showInputBox: _showInputBox,
        showOpenDialog: _showOpenDialog,
        showSaveDialog: _showSaveDialog,
        showWorkspaceFolderPick: _showWorkspaceFolderPick,
    };
}

module.exports = { createDialogs, validateInput };
