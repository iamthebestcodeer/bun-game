import { dotnet } from './_framework/dotnet.js';

const canvas = document.querySelector('#canvas');
const status = document.querySelector('#status');
const bar = document.querySelector('#bar i');
try {
    const runtime = await dotnet
        .withModuleConfig({ onDownloadResourceProgress: (done, total) => { bar.style.width = `${100 * done / Math.max(1, total)}%`; } })
        .create();
    dotnet.instance.Module.canvas = canvas;
    runtime.setModuleImports('storage', {
        read(key) {
            try { return localStorage.getItem(key) ?? ''; }
            catch (error) { console.warn('Cannot read save', error); return ''; }
        },
        write(key, value) {
            try { localStorage.setItem(key, value); }
            catch (error) { console.warn('Cannot store save', error); }
        }
    });
    const { Browser } = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);

    // Fill the page at the screen's own sharpness, within reason for phones.
    function fit() {
        const sharp = Math.min(window.devicePixelRatio || 1, 2);
        const width = Math.max(1, Math.round(canvas.clientWidth * sharp)), height = Math.max(1, Math.round(canvas.clientHeight * sharp));
        // raylib sets its own canvas size at startup, so compare with the canvas and not with the last request.
        if (canvas.width !== width || canvas.height !== height) Browser.Resize(width, height);
        // It also writes fixed pixel sizes into the style; the page's own layout wins.
        if (canvas.style.width || canvas.style.height) canvas.style.width = canvas.style.height = '';
    }
    fit();
    await runtime.runMain();
    status.remove();
    canvas.focus();
    canvas.addEventListener('pointerdown', e => {
        const bounds = canvas.getBoundingClientRect();
        const scale = Math.min(bounds.width / 320, bounds.height / 568);
        Browser.Tap((e.clientX - bounds.left - (bounds.width - 320 * scale) / 2) / scale,
                    (e.clientY - bounds.top - (bounds.height - 568 * scale) / 2) / scale);
    });
    canvas.addEventListener('contextmenu', e => e.preventDefault());
    document.addEventListener('visibilitychange', () => {
        if (document.hidden) Browser.Suspend();
    });
    window.addEventListener('pagehide', () => Browser.Suspend());
    function frame() {
        fit();
        Browser.Frame();
        requestAnimationFrame(frame);
    }
    requestAnimationFrame(frame);
} catch (error) {
    console.error(error);
    status.textContent = 'Could not load the game. Reload to try again.';
}
