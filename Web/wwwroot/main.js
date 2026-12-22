import { dotnet } from './_framework/dotnet.js';

const canvas = document.querySelector('#canvas');
const status = document.querySelector('#status');
const bar = document.querySelector('#bar i');

/// CrazyGames, when the page it gave us includes its SDK. Null everywhere else.
async function crazyGames() {
    const sdk = window.CrazyGames?.SDK;
    if (!sdk) return null;
    try {
        // On other sites it takes seconds to find out that it isn't welcome.
        await Promise.race([sdk.init(), new Promise((_, no) => setTimeout(no, 8000, new Error('No answer')))]);
        if (sdk.environment === 'disabled') return null;
        sdk.game.loadingStart();
        return sdk;
    } catch (error) { console.warn('Playing without CrazyGames', error); return null; }
}
// Their saves follow the player's account. Without one, or where they are turned off, the browser keeps them.
function stored(sdk, use) {
    if (sdk) try { return use(sdk.data); } catch (error) { console.warn('Cannot use cloud saves', error); }
    try { return use(localStorage); } catch (error) { console.warn('Cannot use saves', error); }
}
// Songs beyond the first wait until someone is playing, so the game itself starts sooner.
const songs = ['overdrive', 'overdrive-night', 'avalanche', 'meltdown', 'daybreak', 'boardwalk-night', 'stampede', 'stampede-night', 'hop', 'moonrise'];
async function fetchSongs(files) {
    for (const song of songs.splice(0)) {
        try {
            const reply = await fetch(`assets/${song}.ogg`);
            if (!reply.ok) throw new Error(reply.status);
            files.FS_createDataFile('/assets', `${song}.ogg`, new Uint8Array(await reply.arrayBuffer()), true, false, true);
        } catch (error) { console.warn(`Cannot load ${song}`, error); }
    }
}

try {
    const connecting = crazyGames();
    const runtime = await dotnet
        .withModuleConfig({ onDownloadResourceProgress: (done, total) => { bar.style.width = `${100 * done / Math.max(1, total)}%`; } })
        .create();
    dotnet.instance.Module.canvas = canvas;
    const sdk = await connecting;
    let ad = false;
    const hush = () => Browser.Hush(ad || !!sdk?.game.settings?.muteAudio);
    runtime.setModuleImports('storage', {
        read: key => stored(sdk, s => s.getItem(key)) ?? '',
        write: (key, value) => stored(sdk, s => s.setItem(key, value))
    });
    runtime.setModuleImports('host', {
        playing(on) {
            if (on) sdk?.game.gameplayStart(); else sdk?.game.gameplayStop();
            if (on && songs.length) fetchSongs(dotnet.instance.Module);
        },
        rest() {
            if (!sdk) return false;
            let resting = true;
            const done = () => {
                clearTimeout(patience);
                ad = resting = false;
                hush();
                Browser.Rested();
                canvas.focus();
            };
            // An ad that never answers must not hold up the next climb.
            const patience = setTimeout(done, 5000);
            sdk.ad.requestAd('midgame', {
                adStarted() {
                    clearTimeout(patience);
                    ad = true;
                    hush();
                    if (!resting) Browser.Suspend();
                },
                adFinished: done,
                adError: done
            });
            return resting;
        }
    });
    const { Browser } = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);

    // Fill the page at the screen's own sharpness, within reason for phones.
    function fit() {
        const sharp = Math.min(window.devicePixelRatio || 1, 2);
        const width = Math.max(1, Math.round(canvas.clientWidth * sharp)), height = Math.max(1, Math.round(canvas.clientHeight * sharp));
        // raylib sets its own canvas size at startup, so compare with the canvas and not with the last request.
        if (canvas.width !== width || canvas.height !== height) Browser.Resize(width, height, sharp);
        // It also writes fixed pixel sizes into the style; the page's own layout wins.
        if (canvas.style.width || canvas.style.height) canvas.style.width = canvas.style.height = '';
    }
    fit();
    await runtime.runMain();
    status.remove();
    hush();
    sdk?.game.addSettingsChangeListener(hush);
    sdk?.game.loadingStop();
    canvas.focus();
    canvas.addEventListener('pointerdown', e => {
        const bounds = canvas.getBoundingClientRect();
        const scale = Math.min(bounds.width / 320, bounds.height / 568);
        Browser.Tap((e.clientX - bounds.left - (bounds.width - 320 * scale) / 2) / scale,
                    (e.clientY - bounds.top - (bounds.height - 568 * scale) / 2) / scale);
    });
    canvas.addEventListener('contextmenu', e => e.preventDefault());
    // The page around the game would scroll along with the jumps.
    window.addEventListener('keydown', e => { if (e.key === ' ' || e.key.startsWith('Arrow')) e.preventDefault(); });
    // Phones put the sound to sleep in the background and only wake it for a touch.
    window.addEventListener('pointerup', () => {
        for (const device of window.miniaudio?.devices ?? []) if (device?.webaudio && device.webaudio.state !== 'running') device.webaudio.resume();
    });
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
