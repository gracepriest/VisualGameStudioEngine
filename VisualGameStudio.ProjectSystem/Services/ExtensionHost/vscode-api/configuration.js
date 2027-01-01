'use strict';

const { EventEmitter } = require('./event');

/** The `contributes.configuration` of a package.json, which is one section or a list of them, as key -> default. */
function contributedDefaults(pkg) {
    const sections = [].concat((pkg && pkg.contributes && pkg.contributes.configuration) || []);
    const defaults = {};
    for (const section of sections) {
        for (const [key, property] of Object.entries((section && section.properties) || {})) {
            if (!property) continue;
            defaults[key] = property.default !== undefined ? property.default : emptyValue(property.type);
        }
    }
    return defaults;
}

/** What VS Code answers for a setting whose extension gives it a type but no default. */
function emptyValue(type) {
    switch (Array.isArray(type) ? type[0] : type) {
        case 'boolean': return false;
        case 'number': case 'integer': return 0;
        case 'string': return '';
        case 'array': return [];
        case 'object': return {};
        default: return null;
    }
}

const _copy = value => value === undefined ? undefined : JSON.parse(JSON.stringify(value));
const _has = (object, key) => Object.prototype.hasOwnProperty.call(object, key);

/**
 * The settings one extension sees: the IDE's, over the defaults from its own package.json. Both are flat, with each
 * setting under its full name.
 *
 * @param {object} rpc
 * @param {object} defaults
 */
function createConfiguration(rpc, defaults) {
    let _settings = {};
    const _onDidChange = new EventEmitter();

    /** The setting itself, or an object of everything below that name. */
    function _find(source, fullKey) {
        if (fullKey && _has(source, fullKey)) return source[fullKey];
        const prefix = fullKey ? fullKey + '.' : '';
        let found;
        for (const [key, value] of Object.entries(source)) {
            if (!key.startsWith(prefix)) continue;
            found = found || {};
            const parts = key.slice(prefix.length).split('.');
            let at = found;
            for (const part of parts.slice(0, -1)) {
                if (!_has(at, part) || at[part] === null || typeof at[part] !== 'object') {
                    Object.defineProperty(at, part, { value: {}, enumerable: true, configurable: true, writable: true });
                }
                at = at[part];
            }
            Object.defineProperty(at, parts[parts.length - 1],
                { value, enumerable: true, configurable: true, writable: true });
        }
        if (found) return found;

        // A part of a setting whose value is an object: get('a.b') where 'a' is the setting.
        for (let dot = fullKey.lastIndexOf('.'); dot > 0; dot = fullKey.lastIndexOf('.', dot - 1)) {
            const outer = source[fullKey.slice(0, dot)];
            if (!outer || typeof outer !== 'object') continue;
            return fullKey.slice(dot + 1).split('.')
                .reduce((value, part) => value && typeof value === 'object' ? value[part] : undefined, outer);
        }
        return undefined;
    }

    function getConfiguration(section) {
        const full = key => section ? (key ? `${section}.${key}` : section) : key || '';
        const effective = () => ({ ...defaults, ..._settings });

        const configuration = {
            get(key, defaultValue) {
                const value = _copy(_find(effective(), full(key)));
                return value === undefined ? defaultValue : value;
            },
            has(key) { return _find(effective(), full(key)) !== undefined; },
            inspect(key) {
                return {
                    key: full(key),
                    defaultValue: _copy(_find(defaults, full(key))),
                    globalValue: _copy(_find(_settings, full(key))),
                    workspaceValue: undefined,
                    workspaceFolderValue: undefined,
                };
            },
            update(key, value, configTarget) {
                // true or 1 is the user's settings; without a target, as in VS Code, the workspace's.
                const user = configTarget === true || configTarget === 1;
                return rpc.sendRequest('configuration/update', {
                    key: full(key),
                    value: value === undefined ? null : JSON.stringify(value), // null: take the setting away
                    workspace: !user,
                });
            },
        };

        // VS Code also lets an extension read the settings as plain properties.
        const values = _find(effective(), full());
        if (values && typeof values === 'object' && !Array.isArray(values)) {
            for (const [key, value] of Object.entries(_copy(values))) {
                if (!_has(configuration, key)) Object.defineProperty(configuration, key, { value, enumerable: true });
            }
        }
        return configuration;
    }

    function push(settings) {
        const before = _settings;
        _settings = settings || {};
        const changed = [...new Set([...Object.keys(before), ...Object.keys(_settings)])]
            .filter(key => JSON.stringify(before[key]) !== JSON.stringify(_settings[key]));
        if (!changed.length) return;
        _onDidChange.fire({
            affectsConfiguration: section => changed.some(
                key => key === section || key.startsWith(section + '.') || section.startsWith(key + '.')),
        });
    }

    return { getConfiguration, push, onDidChange: _onDidChange.event };
}

module.exports = { createConfiguration, contributedDefaults };
