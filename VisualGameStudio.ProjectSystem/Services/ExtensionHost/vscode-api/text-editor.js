'use strict';

const types = require('./types');

const _position = p => new types.Position(p.line, p.character);

/** Collects what an extension does in `editor.edit(...)`. */
class EditBuilder {
    constructor(uri) {
        this._uri = uri;
        this.workspaceEdit = new types.WorkspaceEdit();
        this.isEmpty = true;
    }

    replace(location, text) {
        this.isEmpty = false;
        const range = location.start ? location : new types.Range(location, location);
        this.workspaceEdit.replace(this._uri, range, text);
    }

    insert(position, text) {
        this.isEmpty = false;
        this.workspaceEdit.insert(this._uri, position, text);
    }

    delete(range) {
        this.isEmpty = false;
        this.workspaceEdit.delete(this._uri, range);
    }

    setEndOfLine() { /* the IDE keeps the file's own line ends */ }
}

/** A snippet's text with its placeholders filled by their defaults: the editor has no tab stops to offer here. */
function snippetText(snippet) {
    return String(snippet && snippet.value !== undefined ? snippet.value : snippet)
        .replace(/\$\{\d+\|([^,|]*)[^|]*\|\}/g, '$1')
        .replace(/\$\{\d+:([^{}]*)\}/g, '$1')
        .replace(/\$\{\d+\}|\$\d+/g, '');
}

/**
 * The TextEditor an extension sees for a document that is open in the IDE.
 *
 * @param {object} document
 * @param {{ anchor: object, active: object }|undefined} selection
 * @param {{ applyEdit: Function, select: Function }} ide
 */
function createTextEditor(document, selection, ide) {
    const start = { line: 0, character: 0 };
    // An extension may give a plain range, which has a start and an end instead.
    const toSelection = s => new types.Selection(
        _position((s && (s.anchor || s.start)) || start), _position((s && (s.active || s.end)) || start));
    let _selection = toSelection(selection);

    const editor = {
        get document() { return document; },
        get selection() { return _selection; },
        set selection(value) {
            _selection = value;
            ide.select(document.uri, value);
        },
        get selections() { return [_selection]; },
        set selections(values) { if (values && values.length) editor.selection = values[0]; },
        get visibleRanges() { return [new types.Range(0, 0, Math.max(0, document.lineCount - 1), 0)]; },
        options: { tabSize: 4, insertSpaces: true },
        viewColumn: 1,

        async edit(callback) {
            const builder = new EditBuilder(document.uri);
            callback(builder);
            return builder.isEmpty ? true : ide.applyEdit(builder.workspaceEdit);
        },
        insertSnippet(snippet, location) {
            return editor.edit(builder => builder.replace(
                [].concat(location || _selection)[0], snippetText(snippet)));
        },
        setDecorations() { /* the IDE does not draw an extension's decorations */ },
        revealRange() { /* the IDE scrolls to a selection, not to a range */ },
        show() { ide.select(document.uri, _selection); },
        hide() { },

        /** The IDE reported a new selection: nothing to send back. */
        _selectionMoved(value) { _selection = toSelection(value); },
    };
    return editor;
}

module.exports = { createTextEditor, EditBuilder, snippetText };
