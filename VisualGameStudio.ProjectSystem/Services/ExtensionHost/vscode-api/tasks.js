'use strict';

const { Disposable, EventEmitter, CancellationToken } = require('./event');

let _nextExecutionId = 1;

/**
 * Creates the vscode.tasks namespace API.
 *
 * @param {object} rpc   - JSON-RPC module with sendRequest / sendNotification.
 * @param {string} extensionId - The owning extension identifier.
 * @returns {object} tasks namespace
 */
function createTasksApi(rpc, extensionId) {
    /** @type {Map<string, object>} type -> provider */
    const taskProviders = new Map();

    /** Map<executionId, TaskExecution>: the tasks that are running */
    const _running = new Map();

    // Event emitters
    const _onDidStartTask = new EventEmitter();
    const _onDidEndTask = new EventEmitter();
    const _onDidStartTaskProcess = new EventEmitter();
    const _onDidEndTaskProcess = new EventEmitter();

    return {
        // -----------------------------------------------------------------
        // Registration
        // -----------------------------------------------------------------

        /**
         * Register a task provider for the given task type.
         * @param {string} type  - The task type (e.g. 'npm', 'grunt').
         * @param {object} provider - Must implement provideTasks(token) and optionally resolveTask(task, token).
         * @returns {Disposable}
         */
        registerTaskProvider(type, provider) {
            taskProviders.set(type, provider);
            rpc.sendNotification('tasks/register', { type, extensionId });
            return new Disposable(() => {
                taskProviders.delete(type);
                rpc.sendNotification('tasks/unregister', { type, extensionId });
            });
        },

        // -----------------------------------------------------------------
        // Fetch / Execute
        // -----------------------------------------------------------------

        /**
         * Collect tasks from all registered providers, optionally filtered by type.
         * @param {{ type?: string }} [filter]
         * @returns {Promise<object[]>}
         */
        async fetchTasks(filter) {
            const tasks = [];
            for (const [type, provider] of taskProviders) {
                if (filter && filter.type && filter.type !== type) {
                    continue;
                }
                try {
                    const provided = await provider.provideTasks(CancellationToken.None);
                    if (Array.isArray(provided)) {
                        tasks.push(...provided);
                    }
                } catch (_e) {
                    // Individual provider failures should not break collection.
                }
            }
            return tasks;
        },

        /**
         * Execute a task.
         * @param {object} task - The task to execute.
         * @returns {Promise<object>} A TaskExecution.
         */
        async executeTask(task) {
            const run = task.execution;
            if (!run || (run.process === undefined && run.command === undefined && run.commandLine === undefined)) {
                throw new Error(`The task '${task.name}' has nothing the IDE can run`);
            }
            const executionId = `${extensionId}-task-${_nextExecutionId++}`;
            const options = run.options || {};
            const text = value => typeof value === 'object' ? value.value : String(value);
            const execution = {
                task,
                terminate() { rpc.sendNotification('tasks/terminate', { executionId }); },
            };
            // Before the request: a short task can end before its answer arrives.
            _running.set(executionId, execution);
            try {
                await rpc.sendRequest('tasks/executeTask', {
                    executionId,
                    task: {
                        name: String(task.name),
                        isShell: run.process === undefined,
                        command: text(run.process !== undefined ? run.process : run.command || run.commandLine),
                        args: (run.args || []).map(text),
                        cwd: options.cwd || null,
                        env: options.env || null,
                    },
                });
            } catch (err) {
                _running.delete(executionId);
                throw err;
            }
            _onDidStartTask.fire({ execution });
            return execution;
        },

        // -----------------------------------------------------------------
        // Getters
        // -----------------------------------------------------------------

        /** @returns {object[]} Currently active task executions. */
        get taskExecutions() {
            return [..._running.values()];
        },

        // -----------------------------------------------------------------
        // Events
        // -----------------------------------------------------------------

        onDidStartTask: _onDidStartTask.event,
        onDidEndTask: _onDidEndTask.event,
        onDidStartTaskProcess: _onDidStartTaskProcess.event,
        onDidEndTaskProcess: _onDidEndTaskProcess.event,

        // -----------------------------------------------------------------
        // Internal — called by the extension host on IDE notifications.
        // -----------------------------------------------------------------

        /** A task this extension started has ended. */
        _onTaskEnded(executionId, exitCode) {
            const execution = _running.get(executionId);
            if (!execution) return;
            _running.delete(executionId);
            _onDidEndTaskProcess.fire({ execution, exitCode });
            _onDidEndTask.fire({ execution });
        },

        /**
         * Retrieve a registered task provider.
         * @param {string} type
         * @returns {object|undefined}
         */
        _getProvider(type) {
            return taskProviders.get(type);
        },
    };
}

module.exports = { createTasksApi };
