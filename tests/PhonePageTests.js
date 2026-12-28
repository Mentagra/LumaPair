'use strict';

// Optional offline fixtures. From the project root:
//   node --test tests/PhonePageTests.js     (Node.js 18+)
// Exercise the actual inline script with synthetic pixels and an in-memory
// transport. Browser decoding, rendering and device behavior need separate tests.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const html = fs.readFileSync(path.join(__dirname, '..', 'src', 'UI', 'PhoneMatch.html'), 'utf8');
const script = new vm.Script(html.match(/<script>([\s\S]*?)<\/script>/i)[1],
    { filename: 'PhoneMatch.html' });
const token = '0123456789abcdef'.repeat(2);
const reference = { x: 160, y: 180, frame: [255, 16, 96], gray: [127, 129, 131] };
const target = { x: 480, y: 180, frame: [0, 245, 208], gray: [135, 128, 119] };
const expected = '127,129,131,135,128,119';

// Render the desktop pattern independently of the page's recognition algorithm.
// Inside a 100 × 100 marker, a 12 px colored frame and an 8 px dark surround
// enclose a 60 × 60 gray patch. Rotate pixel centers back into the marker's axes.
function raster({ width, height, markers = [reference, target], noise = 0, blurred = false, wallpaper = false }) {
    const rgba = new Uint8ClampedArray(width * height * 4);
    for (let i = 0; i < rgba.length; i += 4) {
        rgba[i] = rgba[i + 1] = rgba[i + 2] = 42;
        rgba[i + 3] = 255;
    }
    if (wallpaper) {
        // A desktop background with both marker colors, dark contours, pale
        // regions and a row of square taskbar icons, but no calibration charts.
        for (let x = 0; x < width; x++) {
            const wave = height / 2 + Math.sin(x / 76) * 70;
            for (let y = 0; y < height; y++) {
                const d = y - wave;
                const band = Math.abs(d);
                let rgb = d < 0 ? reference.frame : target.frame;
                if (band < 32) rgb = [143, 142, 144];
                else if (band < 42) rgb = [15, 15, 15];
                if (y >= height - 42) {
                    const icon = x % 40 < 26 && y >= height - 34 && y < height - 8;
                    rgb = icon ? (x % 80 < 40 ? reference.frame : target.frame) : [18, 18, 18];
                }
                rgba.set(rgb, 4 * (y * width + x));
            }
        }
    }
    for (const marker of markers) {
        const angle = (marker.angle || 0) * Math.PI / 180;
        const c = Math.cos(angle), s = Math.sin(angle);
        const scale = marker.scale || 1, extent = Math.ceil(71 * scale);
        const dark = marker.noSurround ? marker.gray : [16, 16, 16];
        if (marker.streak) {
            // A thin line touching the frame joins it to the image edge,
            // changing the connected component but not the measured area.
            for (let x = marker.x + 49 * marker.streak; x >= 0 && x < width; x += marker.streak) {
                for (let y = marker.y - 1; y <= marker.y; y++) rgba.set(marker.frame, 4 * (y * width + x));
            }
        }
        for (let y = Math.max(0, marker.y - extent); y < Math.min(height, marker.y + extent); y++) {
            for (let x = Math.max(0, marker.x - extent); x < Math.min(width, marker.x + extent); x++) {
                const dx = x + 0.5 - marker.x, dy = y + 0.5 - marker.y;
                const u = (dx * c + dy * s) / (scale * (marker.squeeze || 1));
                const v = (dy * c - dx * s) / scale;
                const distance = Math.max(Math.abs(u), Math.abs(v));
                if (distance >= 50) continue;
                if (marker.gap && v <= -38 && Math.abs(u) < 4) continue;
                if (marker.missingTop && dy <= -38 * scale) continue;
                if (marker.missingRight && dx >= 38 * scale) continue;
                const rgb = distance >= 38 ? marker.frame : distance >= 30 ? dark : marker.gray;
                const i = (y * width + x) * 4;
                // Repeatable, zero-centered noise. Rough samples keep their frame intact.
                const jitter = noise * (((x * 23 + y * 17) % 5) - 2);
                const rough = distance < 30 && marker.rough ? ((x + y) % 2 ? 55 : -55) : 0;
                const flare = marker.flare && distance < 15 ? 22 : 0;
                for (let channel = 0; channel < 3; channel++) rgba[i + channel] = rgb[channel] + jitter + rough + flare;
                if (distance < 30 && marker.transparent) rgba[i + 3] = 0;
            }
        }
    }
    if (blurred) {
        // Two separable box passes approximate a slightly out-of-focus image.
        // All four sides of the fixture have a wide uniform background.
        const temp = rgba.slice();
        for (const [src, dst, stride] of [[rgba, temp, 4], [temp, rgba, 4 * width]]) {
            for (let i = 3 * stride; i < src.length - 3 * stride; i++) {
                let total = 0;
                for (let j = -3; j <= 3; j++) total += src[i + j * stride];
                dst[i] = total / 7;
            }
        }
    }
    return rgba;
}

function element() {
    const children = new Map();
    return {
        dataset: {}, style: {}, classList: { toggle() {} },
        setAttribute() {},
        querySelector(selector) {
            if (!children.has(selector)) children.set(selector, element());
            return children.get(selector);
        }
    };
}

function page(hash = '#' + token, language = 'en-US') {
    const ui = Object.fromEntries(Array.from(html.matchAll(/\bid="([^"]+)"/g), m => [m[1], element()]));
    const samples = [element(), element()];
    const labels = Array.from(html.matchAll(/data-label="([^"]+)"/g), m => ({ dataset: { label: m[1] } }));
    const document = {
        documentElement: {},
        getElementById: id => ui[id],
        querySelectorAll: selector => selector === '.sample' ? samples : labels
    };
    const blobs = new Map();
    let sequence = 0;
    const URL = {
        createObjectURL(file) {
            const url = 'blob:fixture-' + ++sequence;
            blobs.set(url, file);
            return url;
        },
        revokeObjectURL(url) { blobs.delete(url); }
    };
    class Image {
        set src(url) {
            const file = blobs.get(url);
            if (file.broken) return this.onerror();
            this.naturalWidth = file.width;
            this.naturalHeight = file.height;
            this.file = file;
            this.onload();
        }
    }

    // Model the canvas backing store, including requests for smaller subregions.
    const bitmap = {
        drawImage(image) {
            this.width = image.naturalWidth;
            this.pixels = raster(image.file);
        },
        getImageData(x, y, width, height) {
            const data = new Uint8ClampedArray(width * height * 4);
            for (let row = 0; row < height; row++) {
                const start = ((row + y) * this.width + x) * 4;
                data.set(this.pixels.subarray(start, start + 4 * width), row * 4 * width);
            }
            return { data, width, height };
        }
    };
    ui.photo.getContext = () => bitmap;

    const events = {}, location = { hash, pathname: '/' };
    const requests = [], replies = [], timers = new Set();
    script.runInNewContext({
        document, Image, URL, location, navigator: { language },
        history: { replaceState(_, title, url) { location.hash = ''; location.pathname = url; } },
        window: { addEventListener(name, listener) { events[name] = listener; } },
        AbortController,
        setTimeout(fn) { timers.add(fn); return fn; },
        clearTimeout(fn) { timers.delete(fn); },
        async fetch(url, options) {
            requests.push({ url, options });
            const status = replies.length ? replies.shift() : 200;
            if (!status) throw new Error('Simulated offline');
            return { status, ok: status === 200 };
        }
    });

    function load(data = {}, input = ui.gallery) {
        const file = { size: 64000, lastModified: 100, type: 'image/jpeg',
            width: 640, height: 360, ...data };
        input.onchange({ target: { files: [file] } });
        assert.equal(blobs.size, 0, 'Each synthetic image URL must be released');
    }
    return { ui, document, events, location, requests, replies, timers, load,
        initialHeading: ui.heading.textContent,
        step: () => ui.stage.dataset.step, send: () => ui.send.onclick() };
}

function expectPair(p, label) {
    assert.equal(p.step(), 'pick', label);
    assert.equal(p.ui.send.hidden, false, label);
    assert.equal(p.ui.send.disabled, false, label);
    assert.equal(p.ui.message.hidden, true, label);
    assert.equal(p.ui.one.hidden, false, label);
    assert.equal(p.ui.two.hidden, false, label);
}

async function expectRejected(p, data, label, { decoded = true, input = p.ui.gallery } = {}) {
    const count = p.requests.length;
    p.load(data, input);
    assert.equal(p.step(), 'retry', label);
    assert.equal(p.ui.files.hidden, false, label);
    assert.equal(p.ui.guide.hidden, true, label);
    assert.notEqual(p.ui.heading.hidden, true, label);
    assert.match(p.ui.heading.textContent, /\S/, label);
    assert.notEqual(p.ui.heading.textContent, p.initialHeading, label);
    assert.equal(p.ui.message.hidden, false, label);
    assert.match(p.ui.message.textContent, /\S/, label);
    assert.equal(p.ui.picker.hidden, !decoded, label);
    assert.equal(p.ui.photo.width, decoded ? (data.width || 640) : 1, label);
    assert.equal(p.ui.photo.height, decoded ? (data.height || 360) : 1, label);
    assert.equal(p.ui.one.hidden, true, label);
    assert.equal(p.ui.two.hidden, true, label);
    assert.ok(p.ui.send.hidden || p.ui.send.disabled, label);
    await p.send();
    assert.equal(p.requests.length, count, label);
}

test('missing or malformed QR fragment prevents loading and sending', async () => {
    for (const fragment of ['', '#xyz', '#' + token + '0', '#' + token.toUpperCase()]) {
        const p = page(fragment);
        assert.equal(p.step(), 'invalid');
        assert.equal(p.ui.files.hidden, true);
        p.load();
        await p.send();
        assert.equal(p.requests.length, 0);
    }
});

test('automatic selection sends only six RGB bytes in reference-first order, once per photo', async () => {
    const p = page(undefined, 'ru-RU');
    assert.equal(p.document.documentElement.lang, 'ru');
    assert.equal(p.location.hash, '');
    assert.equal(p.location.pathname, '/');
    p.load();
    expectPair(p);
    p.ui.en.onclick();
    assert.equal(p.document.documentElement.lang, 'en');
    assert.equal(p.requests.length, 0);
    const pending = p.send();
    assert.equal(p.step(), 'sending');
    assert.equal(p.ui.send.disabled, true);
    await Promise.all([pending, p.send()]);
    assert.equal(p.requests.length, 1);
    const { url, options } = p.requests[0];
    assert.equal(url, '/measure');
    assert.equal(options.method, 'POST');
    assert.equal(options.mode, 'same-origin');
    assert.equal(options.credentials, 'omit');
    assert.equal(options.redirect, 'error');
    assert.equal(options.cache, 'no-store');
    assert.deepEqual({ ...options.headers }, { 'Content-Type': 'text/plain', 'X-LumaPair': token });
    assert.equal(options.body, expected);
    assert.equal(p.timers.size, 0);
    assert.equal(p.step(), 'done');
    assert.equal(p.ui.photo.width, 1);
    await expectRejected(p, {}, 'same photo submitted twice');
    await expectRejected(p, { markers: [reference], lastModified: 101 }, 'missing target after send');
    p.load({ markers: [reference, { ...target, gray: [128, 129, 130] }] }, p.ui.capture);
    expectPair(p);
    await p.send();
    assert.equal(p.requests[1].options.body, '127,129,131,128,129,130');
});

test('reselecting a sent photo with a new file timestamp does not start another measurement', async () => {
    const p = page();
    p.load();
    expectPair(p);
    await p.send();
    await expectRejected(p, { lastModified: 101 }, 'same pixels, new timestamp', { input: p.ui.capture });
    assert.equal(p.requests.length, 1);
});

test('invalid files and image dimensions clear the previous preview and allow retry', async () => {
    const p = page();
    await expectRejected(p, { markers: [target] }, 'preview before decoder failure');
    for (const data of [{ type: 'image/svg+xml' }, { size: 50 * 1024 * 1024 }, { broken: true },
        { width: 120, height: 90 }, { width: 12000, height: 10000 }]) {
        await expectRejected(p, data, JSON.stringify(data), { decoded: false });
    }
    p.load();
    expectPair(p);
    assert.equal(p.requests.length, 0);
});

test('frame colors define roles across rotations, positions and sizes', async () => {
    const cases = [
        ['upside down', { markers: [{ ...target, x: 160, angle: 180 }, { ...reference, x: 480, angle: 180 }] }],
        ['portrait clockwise', { width: 360, height: 640, markers: [
            { ...reference, x: 180, y: 160, angle: 90 }, { ...target, x: 180, y: 480, angle: 90 }] }],
        ['portrait counterclockwise', { width: 360, height: 640, markers: [
            { ...target, x: 180, y: 160, angle: -90 }, { ...reference, x: 180, y: 480, angle: -90 }] }],
        ['tilted', { markers: [{ ...reference, x: 200, y: 115, angle: 28 },
            { ...target, x: 440, y: 245, angle: 28 }] }],
        ['diagonal', { markers: [{ ...reference, x: 260, y: 120, angle: 45 },
            { ...target, x: 380, y: 240, angle: 45 }] }],
        ['different display sizes', { markers: [{ ...reference, scale: 0.9 }, { ...target, scale: 1.25 }] }]
    ];
    for (const [label, data] of cases) {
        const p = page();
        p.load(data);
        expectPair(p, label);
        await p.send();
        assert.equal(p.requests[0].options.body, expected, label);
    }
});

for (const [label, a, b] of [
    ['thin same-color lines joined to both frames', { streak: -1 }, { streak: 1 }],
    ['eight-pixel gaps in the top bands', { gap: true }, { gap: true }],
    ['almost desaturated frames', { frame: [139, 127, 132] }, { frame: [119, 133, 130] }],
    ['oblique compressed frames', { squeeze: 0.58, angle: 26 }, { squeeze: 0.65, angle: -37 }],
    ['24-pixel frames at the lower size limit', { scale: 0.24 }, { scale: 0.24 }]
]) {
    test('automatic selection handles ' + label, async () => {
        const p = page();
        p.load({ markers: [{ ...reference, ...a }, { ...target, ...b }] });
        expectPair(p, label);
        await p.send();
        assert.equal(p.requests.length, 1);
        assert.equal(p.requests[0].options.body, expected);
    });
}

test('tinted gray centers do not override the frame roles or become extra frames', async () => {
    const cool = [107, 130, 144], warm = [168, 119, 120], green = [94, 122, 123];
    for (const [a, b] of [[cool, warm], [warm, cool], [green, warm], [warm, green]]) {
        const p = page();
        p.load({ markers: [{ ...reference, gray: a }, { ...target, gray: b }] });
        const body = a.concat(b).join(',');
        expectPair(p, body);
        await p.send();
        assert.equal(p.requests[0].options.body, body);
    }
});

test('muted frames and soft focus preserve the sampled center colors', async () => {
    const markers = [
        { ...reference, frame: [169, 104, 128], gray: [107, 130, 144] },
        { ...target, frame: [92, 158, 145], gray: [168, 119, 120] }
    ];
    for (const blurred of [false, true]) {
        const p = page();
        p.load({ markers, blurred });
        expectPair(p, blurred ? 'soft focus' : 'muted frame colors');
        await p.send();
        assert.equal(p.requests[0].options.body, '107,130,144,168,119,120');
    }
});

test('small camera noise preserves the center colors', async () => {
    const p = page();
    p.load({ noise: 2 });
    expectPair(p);
    await p.send();
    const values = p.requests[0].options.body.split(',').map(Number);
    assert.equal(values.length, 6);
    for (const [i, value] of reference.gray.concat(target.gray).entries()) {
        assert.ok(Number.isInteger(values[i]) && Math.abs(values[i] - value) <= 1);
    }
});

test('missing, cropped and ambiguous frames never allow a manual fallback', async () => {
    const p = page();
    for (const [label, markers] of [
        ['plain background', []], ['missing reference', [target]], ['missing target', [reference]],
        ['cropped reference', [{ ...reference, x: 12 }, target]],
        ['cropped target', [reference, { ...target, y: 355 }]],
        ['missing top edge', [{ ...reference, missingTop: true }, target]],
        ['missing right edge', [reference, { ...target, missingRight: true }]],
        ['overlapping frames', [reference, { ...target, x: 223 }]],
        ['two references', [reference, { ...reference, x: 320 }, target]],
        ['two targets', [reference, { ...target, x: 320 }, target]],
        ['unmarked gray centers', [{ ...reference, frame: [80, 80, 80] }, { ...target, frame: [80, 80, 80] }]]
    ]) {
        await expectRejected(p, { markers }, label);
    }
});

test('geometric recovery rejects desktop wallpaper and incomplete lookalikes', async () => {
    const p = page();
    await expectRejected(p, { wallpaper: true, markers: [] }, 'wallpaper and taskbar only');
    await expectRejected(p, { wallpaper: true, markers: [reference] }, 'only one real chart');
    await expectRejected(p, { markers: [{ ...reference, noSurround: true }, target] }, 'missing dark separator');
    await expectRejected(p, { markers: [reference, { ...target, scale: 0.22 }] }, '22-pixel frame');
});

test('a joined third frame makes an otherwise clear pair ambiguous', async () => {
    const p = page();
    await expectRejected(p, { markers: [
        reference, { ...target, x: 320 }, { ...reference, x: 480, streak: 1 }
    ] }, 'third chart touching a same-color line');
});

test('missing both charts explains how to restore the window on the PC', async () => {
    const p = page(undefined, 'ru-RU');
    await expectRejected(p, { markers: [] }, 'desktop wallpaper');
    assert.match(p.ui.message.textContent, /Разверните окно LumaPair/);
    p.ui.en.onclick();
    assert.match(p.ui.message.textContent, /Restore the LumaPair window/);
    p.load();
    expectPair(p);
});

test('clipped, saturated, noisy, transparent and mismatched centers cannot complete a pair', async () => {
    const p = page();
    for (const [label, changes] of [
        ['overexposed', { gray: [255, 255, 255] }], ['too dark', { gray: [18, 18, 18] }],
        ['colored patch', { gray: [190, 90, 90] }], ['severe noise', { rough: true }],
        ['transparent', { transparent: true }], ['brightness mismatch', { gray: [200, 200, 200] }]
    ]) {
        await expectRejected(p, { markers: [reference, { ...target, ...changes }] }, label);
    }
});

test('exposure and reflections report the sample problem even when both frames are clear', async () => {
    const p = page();
    for (const gray of [[4, 5, 6], [255, 255, 255]]) {
        await expectRejected(p, { markers: [{ ...reference, gray }, target] }, 'exposure');
        assert.match(p.ui.message.textContent, /exposure/i);
    }
    await expectRejected(p, { markers: [reference, { ...target, flare: true }] }, 'central reflection');
    assert.match(p.ui.message.textContent, /glare/i);
    p.ui.ru.onclick();
    assert.match(p.ui.message.textContent, /блики/i);
    assert.equal(p.step(), 'retry');
    p.load();
    expectPair(p);
    assert.equal(p.requests.length, 0);
});

test('reset and failed recognition discard both previous readings', async () => {
    const p = page();
    p.load();
    expectPair(p);
    p.ui.reset.onclick();
    assert.equal(p.step(), 'start');
    assert.equal(p.ui.guide.hidden, false);
    assert.equal(p.ui.files.hidden, false);
    assert.equal(p.ui.picker.hidden, true);
    assert.equal(p.ui.photo.width, 1);
    assert.equal(p.ui.photo.height, 1);
    await expectRejected(p, { markers: [target] }, 'stale reference');
    p.load();
    expectPair(p);
    assert.equal(p.requests.length, 0);
});

test('busy and offline responses permit retry, an expired session clears the photo', async () => {
    const p = page();
    p.replies.push(409, 0, 403);
    p.load();
    expectPair(p);
    for (let i = 0; i < 2; i++) {
        await p.send();
        assert.equal(p.step(), 'pick');
        assert.equal(p.ui.message.hidden, false);
        assert.equal(p.ui.send.disabled, false);
    }
    await p.send();
    assert.equal(p.step(), 'invalid');
    assert.equal(p.ui.photo.width, 1);
    await p.send();
    assert.equal(p.requests.length, 3);
    assert.equal(p.timers.size, 0);
});

test('leaving the page aborts a pending request and ignores its late success', async () => {
    const p = page();
    p.load();
    expectPair(p);
    const pending = p.send();
    p.events.pagehide();
    await pending;
    assert.equal(p.requests[0].options.signal.aborted, true);
    assert.equal(p.step(), 'invalid');
    assert.equal(p.ui.photo.width, 1);
    assert.equal(p.timers.size, 0);
});
