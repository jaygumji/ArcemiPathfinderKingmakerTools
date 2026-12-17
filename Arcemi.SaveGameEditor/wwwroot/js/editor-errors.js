(() => {
    const dialog = document.getElementById('editor-error-dialog');
    const text = document.getElementById('editor-error-report');
    const message = document.getElementById('editor-error-message');
    const close = document.getElementById('editor-error-close');
    const status = document.getElementById('editor-error-status');
    const pending = [];
    let finishStartup;
    const startup = new Promise(resolve => { finishStartup = resolve; });
    let reloadRequired = false;

    function show(details, requiresReload) {
        if (dialog.open) {
            if (reloadRequired) return;
            if (!requiresReload) {
                pending.push(details);
                return;
            }
        }

        reloadRequired = requiresReload;
        if (requiresReload) pending.length = 0;
        const version = document.documentElement.dataset.editorVersion;
        const platform = navigator.userAgentData?.platform || navigator.platform;
        text.value = [
            `Arcemi Save Game Editor ${version}`,
            `Platform: ${platform}`,
            `UTC: ${new Date().toISOString()}`,
            `Page: ${location.pathname}`,
            '',
            String(details).replace(/([?&]token=|\/electronAuthToken=)[^\s&]+/gi, '$1[redacted]'),
        ].join('\n');

        message.textContent = requiresReload
            ? 'The editor needs to reload. Copy the report first if you want to share it. Unsaved edits may be lost.'
            : 'The operation failed. You can close this report and continue using the editor.';
        close.textContent = requiresReload ? 'Reload editor' : 'Close';
        status.textContent = '';
        if (!dialog.open) dialog.showModal();
        text.scrollTop = 0;
        finishStartup('error');
    }

    document.getElementById('editor-error-copy').addEventListener('click', async () => {
        try {
            await navigator.clipboard.writeText(text.value);
            status.textContent = 'Report copied.';
        } catch {
            text.select();
            status.textContent = document.execCommand('copy') ? 'Report copied.' : 'Report selected. Use your copy shortcut.';
        }
    });

    close.addEventListener('click', () => {
        if (reloadRequired) location.reload();
        else dialog.close();
    });
    dialog.addEventListener('cancel', event => {
        if (reloadRequired) event.preventDefault();
    });
    dialog.addEventListener('close', () => {
        if (pending.length) show(pending.shift(), false);
    });

    window.arcemiErrors = {
        showRecoverable: details => show(details, false),
        startup,
        // Electron only uses this shorter deadline on the initial hidden page.
        get firstStartup() {
            return Promise.race([startup, new Promise(resolve => {
                setTimeout(() => {
                    if (!document.querySelector('[data-editor-connected]')) resolve('retry');
                }, 10_000);
            })]);
        },
    };
    window.addEventListener('error', event => {
        if (event.error || event.message) show(event.error?.stack || event.message, true);
        else if (event.target instanceof HTMLScriptElement && event.target.src.includes('blazor.server.js')) {
            show('The Blazor client script could not load.', true);
        }
    }, true);
    window.addEventListener('unhandledrejection', event => {
        show(event.reason?.stack || event.reason || 'An asynchronous editor operation failed.', true);
    });

    const circuitBanner = document.getElementById('blazor-error-ui');
    let splash = document.getElementById('editor-connecting');
    let connectionTimer = splash && setTimeout(() => {
        const completed = performance.getEntriesByType('resource')
            .map(entry => new URL(entry.name).pathname)
            .filter(path => path.startsWith('/_blazor/') || path.endsWith('/blazor.server.js'));
        show('Blazor did not render the first interactive component within 45 seconds. '
            + 'Check whether a VPN, proxy or firewall is interfering with the local connection to 127.0.0.1.\n'
            + 'Completed startup requests: ' + (completed.join(', ') || 'none'), true);
    }, 45_000);

    function checkEditorState() {
        if (connectionTimer && document.querySelector('[data-editor-connected]')) {
            clearTimeout(connectionTimer);
            connectionTimer = null;
            splash.querySelector('[role="status"]').textContent = 'Loading game data…';
        }
        if (splash && document.querySelector('[data-editor-ready]')) {
            splash.remove();
            splash = null;
            finishStartup('ready');
        }

        const report = document.querySelector('[data-editor-fatal-report]');
        if (report) show(report.dataset.editorFatalReport, true);
        else if (circuitBanner?.style.display === 'block') {
            show('The Blazor session stopped responding before it could provide an exception.', true);
        }
    }

    const observer = new MutationObserver(checkEditorState);
    observer.observe(document.body, { childList: true, subtree: true });
    if (circuitBanner) observer.observe(circuitBanner, { attributes: true, attributeFilter: ['style'] });
    checkEditorState();
})();
