import { dotnet } from './_framework/dotnet.js';

const canvas = document.querySelector('#canvas');
const status = document.querySelector('#status');
try {
    const runtime = await dotnet.create();
    dotnet.instance.Module.canvas = canvas;
    const key = 'bunrun.save.v1';
    runtime.setModuleImports('storage', {
        read() {
            try { return localStorage.getItem(key) ?? ''; }
            catch (error) { console.warn('Cannot read save', error); return ''; }
        },
        write(value) {
            try { localStorage.setItem(key, value); }
            catch (error) { console.warn('Cannot store save', error); }
        }
    });
    const { Browser } = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    await runtime.runMain();
    function fit() {
        if (canvas.width !== 640) canvas.width = 640;
        if (canvas.height !== 1136) canvas.height = 1136;
        canvas.style.width = "min(100vw, 56.338dvh)";
        canvas.style.height = "auto";
    }
    fit();
    window.addEventListener("resize", fit);
    status.remove();
    canvas.focus();
    canvas.addEventListener('pointerdown', e => {
        const bounds = canvas.getBoundingClientRect();
        Browser.Tap((e.clientX - bounds.left) * 320 / bounds.width,
                    (e.clientY - bounds.top) * 568 / bounds.height);
    });
    document.addEventListener('visibilitychange', () => {
        if (document.hidden) Browser.Suspend();
    });
    window.addEventListener('pagehide', () => Browser.Suspend());
    function frame() {
        Browser.Frame();
        requestAnimationFrame(frame);
    }
    requestAnimationFrame(frame);
} catch (error) {
    console.error(error);
    status.textContent = 'Could not load the game. Reload to try again.';
}
