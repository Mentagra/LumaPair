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
        const dark = marker.noSurround ? marker.gray : marker.band || [16, 16, 16];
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
                for (let channel = 0; channel < 3; channel++) {
                    const light = distance < 30 && marker.light ? marker.light(u,v,x,y,channel) : 0;
                    rgba[i + channel] = rgb[channel] + jitter + rough + flare + light;
                }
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

async function page(hash = '#' + token, language = 'en-US', initialStage = 'base 1 0',
    crypto = require('node:crypto').webcrypto) {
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
            if (file.inaccessible) throw new Error('The gallery no longer grants access');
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
    const phases = [];
    let statusText = initialStage, lifetime='600', receipt=null;
    // Drive gallery timestamps and the preview clock together. Decoding a
    // synthetic photo can cost several real seconds on a busy runner.
    let now=Date.UTC(2025,0,1);
    class PhoneDate extends Date {
        static now(){return now;}
    }
    document.addEventListener=(name,listener)=>{ events[name]=listener; };
    const context = vm.createContext(vm.constants?.DONT_CONTEXTIFY);
    Object.assign(context, {
        document, Image, URL, location, Date:PhoneDate, navigator: { language },
        history: { replaceState(_, title, url) { location.hash = ''; location.pathname = url; } },
        window: { crypto, addEventListener(name, listener) { events[name] = listener; } },
        AbortController,
        setTimeout(fn) { timers.add(fn); return fn; },
        clearTimeout(fn) { timers.delete(fn); },
        async fetch(url, options) {
            if (url === '/stage') {
                phases.push(options);
                if (!statusText) throw new Error('Simulated offline');
                if (typeof statusText === 'number') return { status: statusText, ok: false };
                return { status: 200, ok: true, text: async () => statusText,
                    headers:{get:name=>name==='X-LumaPair-Seconds'?lifetime:
                        name==='X-LumaPair-Attempt'?receipt:null} };
            }
            requests.push({ url, options });
            const status = replies.length ? replies.shift() : 200;
            if (!status) throw new Error('Simulated offline');
            return { status, ok: status === 200 };
        }
    });

    await script.runInContext(context);
    async function poll(text,seconds='600',accepted=null) {
        statusText = text;
        lifetime = seconds;
        receipt = accepted;
        assert.equal(timers.size, 1, 'one pending poll');
        const [next] = timers;
        timers.delete(next);
        await next();
    }
    function load(data = {}, input = ui.gallery) {
        const file = { size: 64000, lastModified: PhoneDate.now(), type: 'image/jpeg',
            width: 640, height: 360, ...data };
        input.onclick({ currentTarget: input });
        input.onchange({ target: { dataset: input.dataset, files: [file] } });
        assert.equal(blobs.size, 0, 'Each synthetic image URL must be released');
    }
    return { ui, document, events, location, requests, replies, timers, load, phases, poll,
        now: PhoneDate.now, advance(ms){now+=ms;},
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

const closeup=(m,extra={})=>({markers:[{...m,x:320,y:180,scale:3,...extra}]});

// Vary image size independently of the camera's scan pattern. The ideal
// reading is the colour at the chart centre averaged across the scan cycle.
function portrait(m,light,width=864) {
    const height=Math.round(width*4/3);
    return {width,height,markers:[{...m,x:Math.round(width*.51),y:Math.round(height*.61),scale:width*.0082,light}]};
}
for(const [name,width,light] of [
    ['scan lines',864,(u,v,x,y)=>24*Math.sin(.72*y+.085*x)],
    ['diagonal moire',1200,(u,v,x,y)=>24*Math.sin(.39*y+.024*x+1.3)],
    ['two scan periods',720,(u,v,x,y)=>20*Math.sin(.088*x+.16*y)+22*Math.sin(.064*x+.73*y)],
    // Two outliers at each end of the sorted readings are trimmed.
    ['isolated corner noise',864,(u,v)=>Math.min(Math.abs(u),Math.abs(v))>11?14*Math.sign(u*v):0],
    ['smooth colour gradient',864,(u,v,x,y,c)=>[.50,.35,.96][c]*v+[.15,.23,0][c]*u],
    ['oblique gradient',864,(u,v)=>.27*u+.94*v]
])test('numbered portrait preserves RGB through '+name,async()=>{
    const p=await page();
    await p.poll('base 1 0 seq 2 2 1');
    p.load(closeup(reference));
    p.load(portrait({...target,gray:[155,157,145]},light,width));
    assert.equal(p.step(),'pick',p.ui.message.textContent);
    assert.equal(p.requests.length,0);
    await p.send();
    const rgb=p.requests[0].options.body.split(',').map(Number);
    assert.deepEqual(rgb.slice(0,3),reference.gray);
    assert.equal(rgb.length,6);
    for(const [i,v] of [155,157,145].entries())assert.ok(Math.abs(v-rgb[i+3])<=2,rgb);
});

test('a bad portrait never replaces or submits the good reading',async()=>{
    const p=await page(undefined,'ru-RU');
    await p.poll('base 1 0 seq 2 2 1');
    p.load(closeup(reference));
    const saved=p.ui.readings.textContent;
    for(const [name,light] of [
        ['glare',(u,v)=>22*Math.exp(-.0046*(u*u+v*v))],
        ['shadow',u=>u<0?-47:0],
        ['bright centre',(u,v)=>Math.max(Math.abs(u),Math.abs(v))<15.5?22:0],
        ['overexposure',()=>130],
        ['extreme slope',(u,v)=>1.25*v],
        // The inner square is uniform and the grid spans only 28 levels,
        // but opposite bright corners cannot be explained by a smooth tilt.
        ['patchy illumination',(u,v)=>Math.abs(u)>11&&Math.abs(v)>4?14*Math.sign(u*v):0],
        ['broad bands',(u,v,x,y)=>20*Math.sin(.075*y)],
        ['heavy interference',(u,v,x,y)=>48*Math.sin(.72*y+.085*x)]
    ]){
        p.load(portrait(target,light));
        assert.equal(p.step(),'retry',name);
        if(name==='heavy interference')assert.match(p.ui.message.textContent,/полосы/);
        if(name==='glare')assert.match(p.ui.message.textContent,/блик/);
        assert.equal(p.ui.readings.textContent,saved,name);
        assert.equal(p.ui.send.hidden,true,name);
        assert.equal(p.requests.length,0,name);
    }
    p.load(portrait(target));
    await p.send();
    assert.equal(p.requests[0].options.body,expected);
});

test('numbered close-ups retain the reference across retries without selecting background objects', async () => {
    const p=await page(undefined,'ru-RU');
    await p.poll('base 1 0 seq 2 2 1');
    assert.match(p.ui.kicker.textContent,/2 экрана.*2 снимка/);
    assert.match(p.ui.heading.textContent,/Ноутбук №1/);
    p.load(closeup(target));
    assert.equal(p.step(),'retry');
    p.load(closeup(reference));
    assert.equal(p.step(),'start');
    assert.equal(p.ui.photo.width,1);
    assert.match(p.ui.frameLabel.textContent,/Бирюзовая.*2/);
    await p.poll('base 1 0 seq 2 2 1');
    p.load(closeup(reference));
    assert.equal(p.step(),'retry');
    assert.match(p.ui.readings.textContent,/127.*129.*131/);
    p.load(closeup(target,{gray:[202,202,202]}));
    assert.equal(p.step(),'retry');
    p.load({markers:[...closeup(target).markers,{...target,x:68,scale:.55}]});
    assert.equal(p.step(),'pick');
    assert.equal(p.requests.length,0);
    await p.send();
    assert.equal(p.requests[0].options.body,expected);
    await p.poll('preview 2 43 seq 2 2 1');
    p.load(closeup(reference));
    assert.equal(p.step(),'retry');
    assert.equal(p.ui.readings.hidden,true);
});

test('the phone clears partial batches on a new round, expiry, and monitor change', async () => {
    const p=await page();
    await p.poll('base 1 0 seq 3 2 1');
    p.load(closeup(reference));
    p.load(closeup(target));
    assert.equal(p.step(),'start');
    assert.equal(p.ui.send.hidden,true);
    await p.poll('base 2 0 seq 3 2 1');
    assert.equal(p.ui.readings.hidden,true);
    assert.match(p.ui.heading.textContent,/№1/);
    p.load(closeup(reference));
    await p.poll('preview 3 42 seq 3 3 1');
    assert.match(p.ui.heading.textContent,/№1/);
    p.load(closeup(reference));
    assert.match(p.ui.heading.textContent,/№3/);
    await p.poll('timeout 3 0 seq 3 3 1');
    p.load(closeup(target));
    await p.send();
    assert.equal(p.requests.length,0);
    assert.equal(p.step(),'done');
    assert.equal(p.ui.readings.hidden,true);
});

test('a different tab advanced the round while our POST was offline',async()=>{
    const initial='preview 7 41 seq 2 2 1',next='retrytarget 8 23 seq 2 2 1';
    const a=await page(undefined,'en-US',initial),b=await page(undefined,'ru-RU',initial);
    assert.match(a.ui.privacy.textContent,/RGB.*measurement number.*temporary ID.*attempt/i);
    assert.match(a.ui.privacy.textContent,/Photos stay on this phone.*trusted Wi-Fi.*HTTP is unencrypted/i);
    assert.match(b.ui.privacy.textContent,/RGB.*номер замера.*временный идентификатор отправки/i);
    assert.match(b.ui.privacy.textContent,/Фото остаются на телефоне.*доверенный Wi-Fi.*HTTP не зашифрован/i);
    for(const p of [a,b]){
        p.load(closeup(reference,p===a?{}:{gray:[128,130,132]}));
        p.load(closeup(target));
        if(p===a)p.replies.push(0);
        await p.send();
    }
    const accepted=b.requests[0].options.headers['X-LumaPair-Attempt'];
    await a.poll(next,'600',accepted);
    assert.equal(a.ui.readings.hidden,true,'do not retain an unaccepted reading from tab A');
    assert.match(a.ui.hint.textContent,/two fresh photos/i);
    assert.equal(a.requests.length,1);
    assert.ok(/^[0-9a-f]{24}$/.test(accepted));
    assert.ok(a.requests[0].options.headers['X-LumaPair-Attempt']!==accepted);
    await b.poll(next,'600',accepted);
    assert.deepEqual(b.ui.summary.textContent.match(/№\d+/g),['№1']);
    assert.match(b.ui.frameLabel.textContent,/№2/);
    const legacy=await page(undefined,'en-US',initial,null);
    legacy.load(closeup(reference));
    legacy.load(closeup(target));
    legacy.replies.push(0);
    await legacy.send();
    assert.ok(!('X-LumaPair-Attempt' in legacy.requests[0].options.headers));
    await legacy.poll(next);
    assert.equal(legacy.ui.readings.hidden,true);
});

for(const [phase,language,lost] of [['retryref','ru-RU',true],['retrytarget','en-US',false]]){
    test(phase+' keeps only the requested counterpart from the latest submitted check',async()=>{
        const suffix=' seq 3 3 1';
        const p=await page(undefined,language,'preview 8 47'+suffix);
        p.load(closeup(reference));
        p.load(closeup(target));
        if(lost)p.replies.push(0);
        await p.send();
        assert.equal(p.requests[0].options.body,expected);
        if(lost){
            assert.equal(p.ui.send.disabled,true);
            await p.poll('');
            assert.equal(p.ui.connection.hidden,false);
            await p.poll(409); // The PC is publishing the accepted attempt.
            assert.equal(p.ui.send.disabled,true);
        }else await p.poll('wait 8 0'+suffix);
        await p.poll(phase+' 9 23'+suffix,'600',p.requests[0].options.headers['X-LumaPair-Attempt']);
        const redoRef=phase==='retryref',number=redoRef?1:3,kept=redoRef?3:1;
        assert.equal(p.step(),'start');
        assert.equal(p.ui.photo.width,1);
        assert.match(p.ui.journey.textContent,/3 \/ 4/);
        assert.match(p.ui.count.textContent,/23/);
        assert.match(p.ui.hint.textContent,redoRef?/проба ещё идёт/i:/preview is still running/i);
        assert.deepEqual(p.ui.hint.textContent.match(/№\d+/g),['№'+kept,'№'+number],
            'identify the retained and requested screen explicitly');
        assert.doesNotMatch(p.ui.hint.textContent,/camera|light|камер|освещ/i);
        assert.deepEqual(p.ui.summary.textContent.match(/№\d+/g),['№'+kept]);
        assert.match(p.ui.progress.textContent,/1\D+1/);
        for(const id of ['heading','frameLabel','captureLabel'])assert.match(p.ui[id].textContent,new RegExp('№'+number));
        assert.equal(p.ui.send.hidden,true);
        await p.send();
        assert.equal(p.requests.length,1);
        p.load(closeup(redoRef?reference:target));
        assert.equal(p.step(),'retry','do not accept the old photo again');
        const replacement=closeup(redoRef?reference:target,{gray:[130,133,134]});
        p.load({...replacement,lastModified:p.now()-100000});
        assert.equal(p.step(),'retry','gallery item from before the preview');
        p.load(closeup(redoRef?reference:target,{gray:[202,202,202]}));
        assert.equal(p.step(),'retry');
        assert.match(p.ui.message.textContent,new RegExp('№'+kept));
        p.load(replacement);
        assert.equal(p.step(),'pick');
        assert.deepEqual(p.ui.summary.textContent.match(/№\d+/g),['№1','№3']);
        assert.match(p.ui.reset.textContent,new RegExp('№'+number));
        p.ui.reset.onclick();
        await p.poll(phase+' 9 9'+suffix);
        assert.equal(p.step(),'start');
        assert.deepEqual(p.ui.summary.textContent.match(/№\d+/g),['№'+kept]);
        assert.equal(p.ui.count.dataset.urgent,'true');
        assert.match(p.ui.hint.textContent,redoRef?/вернутся прежние цвета/i:/original colors will return/i);
        p.load(replacement);
        assert.equal(p.requests.length,1,'one new reading alone is never permission to send it');
        await p.send();
        assert.equal(p.requests[1].options.headers['X-LumaPair-Round'],'9');
        assert.equal(p.requests[1].options.body,redoRef?'130,133,134,135,128,119':'127,129,131,130,133,134');
        // A later request for the opposite frame must keep the replacement,
        // not the value from the first pair.
        await p.poll((redoRef?'retrytarget':'retryref')+' 10 7'+suffix);
        assert.match(p.ui.readings.textContent,/130.*133.*134/);
        assert.match(p.ui.frameLabel.textContent,new RegExp('№'+kept));
        p.load(closeup(redoRef?target:reference,{gray:[129,130,132]}));
        assert.equal(p.step(),'pick');
        await p.send();
        assert.equal(p.requests[2].options.body,redoRef?'130,133,134,129,130,132':'129,130,132,130,133,134');
        await p.poll('confirm 10 5'+suffix);
        expectPcAction(p,'confirm',true);
        await p.poll('saved 10 0'+suffix);
        expectPcAction(p,'saved');
        assert.equal(p.requests.length,3);
    });
}

test('a retry without a matching submitted preview asks for two new photos',async()=>{
    for(const [label,initial,next,intermediate] of [
        ['new phone',null,'retrytarget 8 23 seq 2 2 1'],
        ['base','base 7 0 seq 2 2 1','retrytarget 8 23 seq 2 2 1'],
        ['skipped round','preview 6 41 seq 2 2 1','retryref 8 23 seq 2 2 1'],
        ['other monitor','preview 7 41 seq 3 2 1','retrytarget 8 23 seq 3 3 1'],
        ['new layout','preview 7 41 seq 2 2 1','retryref 8 23 seq 3 2 1'],
        ['new reference','preview 7 41 seq 2 2 1','retrytarget 8 23 seq 2 2 0'],
        ['new comparison','preview 7 41 seq 2 2 1','retrytarget 8 23 seq 2 2 1','base 8 0 seq 2 2 1'],
        ['previous result','preview 7 41 seq 2 2 1','retrytarget 8 23 seq 2 2 1','retake 7 0 seq 2 2 1'],
        ['not sent','preview 7 41 seq 2 2 1','retrytarget 8 23 seq 2 2 1'],
        ['missing receipt','preview 7 41 seq 2 2 1','retrytarget 8 23 seq 2 2 1'],
        ['rejected','preview 7 41 seq 2 2 1','retrytarget 8 23 seq 2 2 1'],
        // Windows could not revalidate the adapter, so this page's pair
        // never reached the editor. Another open page advanced the round.
        ['adapter unavailable','preview 7 41 seq 2 2 1','retrytarget 8 23 seq 2 2 1']
    ]){
        const p=await page(undefined,'en-US',initial||next);
        if(initial){
            p.load(closeup(reference));
            p.load(closeup(target));
            if(label==='rejected')p.replies.push(409);
            if(label==='missing receipt')p.replies.push(0);
            if(label==='adapter unavailable')p.replies.push(503);
            if(label!=='not sent')await p.send();
            if(intermediate)await p.poll(intermediate);
            await p.poll(next);
        }
        assert.equal(p.step(),'start',label);
        assert.equal(p.ui.readings.hidden,true,label);
        assert.match(p.ui.frameLabel.textContent,/№1/,label);
        assert.match(p.ui.hint.textContent,/two fresh photos/i,label);
        p.load(closeup(reference,{gray:[128,130,132]}));
        assert.equal(p.step(),'start',label);
        assert.equal(p.ui.send.hidden,true,label);
        p.load(closeup(target,{gray:[129,131,133]}));
        assert.equal(p.step(),'pick',label);
        await p.send();
        assert.equal(p.requests.at(-1).options.body,'128,130,132,129,131,133',label);
        assert.equal(p.requests.at(-1).options.headers['X-LumaPair-Round'],'8',label);
    }
});

test('single retake can be discarded, and timeout erases the pending second reading',async()=>{
    const p=await page(undefined,'ru-RU','preview 2 36 seq 2 2 1');
    p.load(closeup(reference));
    p.load(closeup(target));
    await p.send();
    await p.poll('retryref 3 12 seq 2 2 1');
    assert.equal(p.ui.undo.hidden,false);
    assert.match(p.ui.undo.textContent,/оба экрана/);
    p.ui.undo.onclick();
    assert.equal(p.ui.readings.hidden,true);
    assert.match(p.ui.frameLabel.textContent,/№1/);
    p.load(closeup(reference,{gray:[126,127,129]}));
    assert.match(p.ui.frameLabel.textContent,/№2/);
    await p.poll('retake 3 0 seq 2 2 1');
    expectPcAction(p,'retake');
    assert.match(p.ui.hint.textContent,/прежние цвета вернулись/i);
    assert.doesNotMatch(p.ui.hint.textContent,/освещ|камер/i);
    await p.send();
    assert.equal(p.requests.length,1);
});

test('a lost response cannot replay a three-screen batch or its individual photos', async () => {
    const p=await page();
    await p.poll('base 1 0 seq 3 2 1');
    p.load(closeup(reference));
    p.load(closeup(target));
    p.load(closeup(target));
    assert.equal(p.step(),'retry');
    p.load(closeup(target,{gray:[128,133,129]}));
    p.replies.push(0);
    await p.send();
    assert.equal(p.requests[0].options.body,expected+',128,133,129');
    await p.poll('review 1 0 seq 3 2 1');
    assert.equal(p.step(),'done');
    await p.poll('preview 2 40 seq 3 2 1');
    p.load(closeup(reference));
    assert.equal(p.step(),'retry');
    assert.equal(p.requests.length,1);
});

const finalStages=['timeout','missed','unchanged','reverted','notapplied','savefailed',
    'verifyfailed','retake','saved','matched','limited','check'];

function expectPcAction(p,stage,counting=false){
    assert.equal(p.step(),'done',stage);
    assert.equal(p.ui.connection.hidden,true,stage);
    for(const id of ['files','focus','readings','details','picker','send','reset','undo'])
        assert.equal(p.ui[id].hidden,true,stage+' hides '+id);
    assert.equal(p.ui.count.hidden,!counting,stage);
    assert.equal(p.ui.photo.width,1,stage);
    assert.match(p.ui.heading.textContent,/\S/,stage);
    assert.equal(p.ui.hint.hidden,false,stage);
    assert.match(p.ui.hint.textContent,/\S/,stage);
}

test('joining a preview with 60 seconds left accepts a photo taken 20 seconds ago',async()=>{
    const p=await page();
    await p.poll('preview 2 60 seq 2 2 1');
    p.load({...closeup(reference),lastModified:p.now()-40000});
    assert.equal(p.step(),'retry');
    p.load({...closeup(reference),lastModified:p.now()-20000});
    assert.equal(p.step(),'start');
    assert.match(p.ui.frameLabel.textContent,/№2/);
    assert.equal(p.ui.readings.hidden,false);
});

test('a mode change drops pending readings and a late camera callback',async()=>{
    const p=await page(undefined,'en-US','base 1 0 seq 2 2 1');
    p.load(closeup(reference));
    const input=p.ui.capture;
    input.onclick({currentTarget:input});
    await p.poll('unlock 2 0 seq 2 2 1');
    expectPcAction(p,'unlock');
    assert.equal(p.ui.readings.textContent,'');
    await p.poll('base 3 0 seq 2 2 1');
    assert.match(p.ui.frameLabel.textContent,/№1/);
    input.onchange({target:{dataset:input.dataset,files:[{type:'image/jpeg',size:100}]}});
    assert.equal(p.step(),'retry');
    assert.match(p.ui.message.textContent,/earlier/);
    assert.equal(p.ui.readings.hidden,true);
    assert.equal(p.requests.length,0);
});

for(const language of ['ru-RU','en-US']){
    test('older mode prompts defer to the PC and require a fresh series in '+language,async()=>{
        const p=await page(undefined,language,'unlock 1 0 seq 3 2 1'),ru=language==='ru-RU';
        async function mode(stage,number,posts){
            expectPcAction(p,stage);
            assert.equal(p.ui.stage.dataset.tone,'warn');
            assert.equal(p.ui.journey.hidden,true);
            assert.equal(p.ui.linkTime.hidden,false);
            assert.ok(p.ui.kicker.textContent.includes('№'+number));
            const hint=p.ui.hint.textContent;
            assert.match(hint,ru?/на компьютере/i:/on the PC/i);
            assert.match(hint,/LumaPair/);
            if(stage==='unlock')assert.match(hint,ru?/все экраны по порядку/i:/all screens in order/i);
            else assert.match(hint,ru?/настройки цвета/i:/color settings/i);
            assert.doesNotMatch(hint,/custom color|check mode|режим|monitor.*menu/i);
            assert.doesNotMatch(p.ui.heading.textContent+' '+hint,/блокирует|заново|пересним|повторной|blocking|again|retake/i);
            assert.doesNotMatch(hint,/90|Следующий экран|Next screen/i);
            p.load(closeup(reference));
            await p.send();
            assert.equal(p.requests.length,posts);
            expectPcAction(p,stage);
        }
        await mode('unlock',2,0);
        await p.poll('base 2 0 seq 3 2 1');
        p.load(closeup(reference));
        p.load(closeup(target));
        p.load(closeup(target,{gray:[128,130,132]}));
        await p.send();
        assert.equal(p.requests[0].options.body,expected+',128,130,132');
        await p.poll('matched 2 0 seq 3 2 1');
        await p.poll('unlock 3 0 seq 3 3 1');
        await mode('unlock',3,1);
        await p.poll('wait 4 0 seq 3 3 1');
        await p.poll('locked 4 0 seq 3 3 1');
        await mode('locked',3,1);
        await p.poll('base 4 0 seq 3 3 1');
        assert.equal(p.step(),'start');
        assert.match(p.ui.frameLabel.textContent,/№1/);
        assert.equal(p.ui.readings.textContent,'');
        p.load(closeup(reference));
        assert.equal(p.step(),'retry','the first series cannot be reused');
        p.load(closeup(reference,{gray:[131,133,135]}));
        assert.match(p.ui.frameLabel.textContent,/№2/);
        p.load(closeup(target,{gray:[133,131,129]}));
        assert.equal(p.ui.send.hidden,true);
        assert.match(p.ui.frameLabel.textContent,/№3/);
        p.load(closeup(target,{gray:[137,135,132]}));
        assert.equal(p.requests.length,1);
        await p.send();
        assert.equal(p.requests.length,2);
        assert.equal(p.requests[1].options.body,'131,133,135,133,131,129,137,135,132');
        assert.equal(p.requests[1].options.headers['X-LumaPair-Round'],'4');
        assert.ok(p.phases.every(req=>req.method==='GET'&&!req.body&&req.headers['X-LumaPair']===token));
    });
    test('QR renewal at 90 seconds retains the PC review and caps both clocks in '+language,async()=>{
        const ru=language==='ru-RU',stage='review 1 0 seq 3 3 1';
        const p=await page(undefined,language,stage);
        await p.poll(stage,'91');
        assert.match(p.ui.hint.textContent,ru?/Попробовать на 90 секунд/:/Try for 90 seconds/);
        await p.poll(stage,'90');
        expectPcAction(p,'review');
        assert.equal(p.ui.linkTime.dataset.urgent,'true');
        assert.match(p.ui.hint.textContent,ru?/Новый QR-код/:/New QR code/);
        assert.doesNotMatch(p.ui.hint.textContent,/Попробовать на 90 секунд|Try for 90 seconds/);
        await p.poll(403);
        assert.equal(p.step(),'invalid');
        const fresh=await page('#'+'cd'.repeat(16),language,stage);
        expectPcAction(fresh,'review');
        assert.match(fresh.ui.hint.textContent,/№1.*№3/);
        assert.equal(fresh.requests.length,0);
        await fresh.poll('preview 2 85 seq 3 3 1','62');
        assert.match(fresh.ui.count.textContent,/62/);
        await fresh.poll('confirm 2 33 seq 3 3 1','8');
        assert.match(fresh.ui.count.textContent,ru?/сеанса.*8 с/:/Session.*8 s/);
        assert.equal(fresh.ui.count.dataset.urgent,'true');
        await fresh.poll('');
        assert.equal(fresh.ui.count.hidden,true);
        assert.doesNotMatch(fresh.ui.hint.textContent,/Сохранить изменения|Keep changes/);
        await fresh.poll('saved 2 0 seq 3 3 1','6');
        const title=fresh.ui.heading.textContent;
        assert.match(title,ru?/сохранены/i:/saved/i);
        await fresh.poll(404);
        assert.equal(fresh.ui.heading.textContent,title);
        assert.equal(fresh.ui.linkTime.hidden,true);
        assert.equal(fresh.ui.files.hidden,true);
        assert.equal(fresh.timers.size,0);
        assert.doesNotMatch(fresh.ui.hint.textContent,/QR/);
    });
    test('a rejected third close-up never asks to retake a pair in '+language,async()=>{
        const p=await page(undefined,language,'base 1 0 seq 3 2 1');
        p.load(closeup(reference));
        p.load(closeup(target));
        const readings=p.ui.readings.textContent;
        const input=p.ui.capture;
        input.onchange({target:{dataset:{round:'old'},files:[{type:'image/jpeg',size:100}]}});
        assert.equal(p.step(),'retry');
        assert.match(p.ui.message.textContent,/earlier|предыдущему/);
        assert.doesNotMatch(p.ui.message.textContent,/both|оба/i);
        p.load(closeup(target,{gray:[200,200,200]}));
        assert.equal(p.step(),'retry');
        assert.match(p.ui.message.textContent,/№1/);
        assert.match(p.ui.frameLabel.textContent,/№3/);
        assert.equal(p.ui.readings.textContent,readings);
        assert.equal(p.requests.length,0);
    });
    test('numbered workflow names the PC actions and follows the 90 second clock in '+language,async()=>{
        const p=await page(undefined,language),ru=language==='ru-RU';
        const phase=text=>p.poll(text+' seq 2 2 1');
        await phase('base 1 0');
        p.load(closeup(reference));
        p.load(closeup(target));
        await p.send();
        await phase('review 1 0');
        expectPcAction(p,'review');
        assert.match(p.ui.hint.textContent,ru?/попробовать\s+на\s+90\s+секунд/i:/try\s+for\s+90\s+seconds/i);
        p.load(closeup(reference));
        await p.send();
        assert.equal(p.requests.length,1);
        await phase('preview 2 90');
        assert.equal(p.ui.files.hidden,false);
        assert.match(p.ui.count.textContent,/90/);
        // At the start of the preview, a photo taken during PC review is stale.
        p.load({...closeup(reference,{gray:[128,130,132]}),lastModified:p.now()-15000});
        assert.equal(p.step(),'retry');
        assert.equal(p.ui.readings.hidden,true);
        await phase('preview 2 60');
        p.load(closeup(reference,{gray:[128,130,132]}));
        assert.equal(p.step(),'start');
        assert.match(p.ui.frameLabel.textContent,/№2/);
        await phase('preview 2 45');
        assert.equal(p.ui.readings.hidden,false);
        p.load(closeup(target,{gray:[129,131,131]}));
        await p.send();
        assert.equal(p.requests[1].options.body,'128,130,132,129,131,131');
        await phase('confirm 2 42');
        expectPcAction(p,'confirm',true);
        assert.match(p.ui.hint.textContent,ru?/сохранить\s+изменения/i:/keep\s+changes/i);
        await phase('confirm 2 1');
        assert.equal(p.ui.count.dataset.urgent,'true');
        await phase('saved 2 0');
        expectPcAction(p,'saved');
        assert.equal(p.requests.length,2);
    });
    test('each final result stays visible until a PC restart in '+language,async()=>{
        const p=await page(undefined,language);
        const messages=new Set();
        let round=1;
        const stage=(name,seconds=0)=>p.poll(name+' '+round+' '+seconds+' seq 2 2 1');
        await stage('base');
        for(const result of finalStages){
            assert.equal(p.step(),'start',result);
            assert.equal(p.ui.files.hidden,false);
            assert.match(p.ui.frameLabel.textContent,/№1/);
            assert.equal(p.ui.readings.hidden,true);
            if(!['matched','limited','check'].includes(result))await stage('review');
            if(!['matched','limited','check','notapplied'].includes(result)){
                ++round;
                await stage('preview',85);
                p.load(closeup(reference));
                assert.equal(p.ui.readings.hidden,false);
                if(['missed','saved','savefailed','verifyfailed'].includes(result))await stage('confirm',12);
            }
            await stage(result);
            expectPcAction(p,result);
            const tone=p.ui.stage.dataset.tone;
            assert.ok(['good','warn','neutral'].includes(tone),result);
            assert.equal(tone==='good',['saved','matched'].includes(result),result);
            const message=p.ui.heading.textContent+' '+p.ui.hint.textContent;
            if(result==='limited'){
                assert.equal(tone,'warn');
                assert.match(message,language==='ru-RU'?/различаются/i:/still differ/i);
                assert.match(message,language==='ru-RU'?/Новое сравнение/:/New comparison/);
                assert.match(message,/RGB/);
            }
            if(result==='notapplied'){
                assert.match(message,/Windows/);
                assert.match(message,/HDR/);
                assert.match(message,/DDC\/CI/);
            }
            if(['notapplied','verifyfailed','check'].includes(result)){
                assert.match(message,language==='ru-RU'?/Обновить/:/Refresh/);
                assert.match(message,language==='ru-RU'?/Камера телефона · QR/:/Phone camera · QR/);
                assert.doesNotMatch(message,/custom|preset|color mode|пресет|режим/i);
            }
            assert.ok(!messages.has(message),'ambiguous final result '+result);
            messages.add(message);
            assert.doesNotMatch(p.ui.kicker.textContent,/values sent|значения отправлены/i);
            // A stale picker callback or a second poll is not a new comparison.
            p.load(closeup(target));
            await p.send();
            await stage(result);
            expectPcAction(p,result);
            assert.equal(p.ui.heading.textContent+' '+p.ui.hint.textContent,message);
            assert.equal(p.requests.length,0);
            ++round;
            await stage('base');
        }
    });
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
        const p = await page(fragment);
        assert.equal(p.step(), 'invalid');
        assert.equal(p.ui.files.hidden, true);
        p.load();
        await p.send();
        assert.equal(p.requests.length, 0);
    }
});

test('automatic selection sends only six RGB bytes in reference-first order, once per photo', async () => {
    const p = await page(undefined, 'ru-RU');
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
    assert.deepEqual({ ...options.headers }, { 'Content-Type': 'text/plain', 'X-LumaPair': token, 'X-LumaPair-Round': '1' });
    assert.equal(options.body, expected);
    assert.equal(p.timers.size, 1);
    assert.equal(p.step(), 'done');
    assert.equal(p.ui.photo.width, 1);
    await p.poll('review 1 0');
    assert.equal(p.ui.files.hidden, true);
    await p.poll('preview 2 90');
    await expectRejected(p, {}, 'same photo submitted twice');
    await expectRejected(p, { markers: [reference] }, 'missing target after send');
    p.load({ markers: [reference, { ...target, gray: [128, 129, 130] }] }, p.ui.capture);
    expectPair(p);
    await p.send();
    assert.equal(p.requests[1].options.body, '127,129,131,128,129,130');
    assert.equal(p.requests[1].options.headers['X-LumaPair-Round'], '2');
});

test('reselecting a sent photo with a new file timestamp does not start another measurement', async () => {
    const p = await page();
    p.load();
    expectPair(p);
    await p.send();
    await p.poll('preview 2 39');
    await expectRejected(p, { lastModified: p.now() + 1000 }, 'same pixels, new timestamp', { input: p.ui.capture });
    assert.equal(p.requests.length, 1);
});

test('invalid files and image dimensions clear the previous preview and allow retry', async () => {
    const p = await page();
    await expectRejected(p, { markers: [target] }, 'preview before decoder failure');
    for (const data of [{ type: 'image/svg+xml' }, { size: 50 * 1024 * 1024 }, { broken: true },
        { inaccessible:true }, { size:0 }, { type:'application/octet-stream',name:'bad.svg' },
        { width: 120, height: 90 }, { width: 12000, height: 10000 }]) {
        await expectRejected(p, data, JSON.stringify(data), { decoded: false });
    }
    p.load({ type:'application/octet-stream',name:'IMG_0088.JPG' });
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
        const p = await page();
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
        const p = await page();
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
        const p = await page();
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
        const p = await page();
        p.load({ markers, blurred });
        expectPair(p, blurred ? 'soft focus' : 'muted frame colors');
        await p.send();
        assert.equal(p.requests[0].options.body, '107,130,144,168,119,120');
    }
});

test('small camera noise preserves the center colors', async () => {
    const p = await page();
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
    const p = await page();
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
    const p = await page();
    await expectRejected(p, { wallpaper: true, markers: [] }, 'wallpaper and taskbar only');
    await expectRejected(p, { wallpaper: true, markers: [reference] }, 'only one real chart');
    await expectRejected(p, { markers: [{ ...reference, noSurround: true }, target] }, 'missing dark separator');
    await expectRejected(p, { markers: [reference, { ...target, scale: 0.22 }] }, '22-pixel frame');
});

test('a joined third frame makes an otherwise clear pair ambiguous', async () => {
    const p = await page();
    await expectRejected(p, { markers: [
        reference, { ...target, x: 320 }, { ...reference, x: 480, streak: 1 }
    ] }, 'third chart touching a same-color line');
});

test('a pale detail on a dark tinted desk is not a third display', async () => {
    // A shadow has just one transition. The same tinted surface continues
    // outwards beyond the small grey detail, without a brighter coloured rim.
    for (const tint of [[17, 34, 32], [34, 17, 25]]) {
        const p = await page();
        const detail = { x: 298, y: 292, scale: 0.46, angle: 9, gray: [55, 76, 62],
            frame: tint, band: tint };
        p.load({ markers: [target, reference, detail] });
        expectPair(p, 'ignore the shadow');
        await p.send();
        assert.equal(p.requests[0].options.body, expected);
        const alone = await page();
        await expectRejected(alone, { markers: [tint[0] < tint[1] ? reference : target, detail] },
            'the same shadow cannot supply a missing screen');
        assert.match(alone.ui.message.textContent, /frame is missing/i);
    }
});

test('a small dim third display with a distinct rim still prevents sending', async () => {
    for (const frame of [[11, 83, 74], [86, 12, 37]]) {
        const p = await page();
        const extra = { x: 298, y: 292, scale: 0.46, angle: 9, gray: [55, 62, 62], frame };
        await expectRejected(p, { markers: [reference, target, extra] }, 'third display');
        assert.match(p.ui.message.textContent, /more than one frame/i);
    }
});

test('missing both charts explains how to restore the window on the PC', async () => {
    const p = await page(undefined, 'ru-RU');
    await expectRejected(p, { markers: [] }, 'desktop wallpaper');
    assert.match(p.ui.message.textContent, /Разверните окно LumaPair/);
    p.ui.en.onclick();
    assert.match(p.ui.message.textContent, /Restore the LumaPair window/);
    p.load();
    expectPair(p);
});

test('clipped, saturated, noisy, transparent and mismatched centers cannot complete a pair', async () => {
    const p = await page();
    for (const [label, changes] of [
        ['overexposed', { gray: [255, 255, 255] }], ['too dark', { gray: [18, 18, 18] }],
        ['colored patch', { gray: [190, 90, 90] }], ['severe noise', { rough: true }],
        ['transparent', { transparent: true }], ['brightness mismatch', { gray: [200, 200, 200] }]
    ]) {
        await expectRejected(p, { markers: [reference, { ...target, ...changes }] }, label);
    }
});

test('exposure and reflections report the sample problem even when both frames are clear', async () => {
    const p = await page();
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
    const p = await page();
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
    const p = await page();
    p.replies.push(409, 0, 403);
    p.load();
    expectPair(p);
    await p.send();
    assert.equal(p.ui.message.hidden, false);
    assert.equal(p.ui.send.disabled, false);
    await p.send();
    assert.equal(p.step(), 'pick');
    assert.equal(p.ui.message.hidden, false);
    assert.equal(p.ui.send.disabled, true);
    await p.poll('base 1 0');
    expectPair(p, 'manual retry only after the PC confirms the same round');
    await p.send();
    assert.equal(p.step(), 'invalid');
    assert.equal(p.ui.photo.width, 1);
    await p.send();
    assert.equal(p.requests.length, 3);
    assert.equal(p.timers.size, 0);
});

test('network recovery checks the PC after a lost reply without a second POST', async () => {
    for (const status of [0,503,500]) {
        const p=await page(undefined,'ru-RU');
        p.load();
        p.replies.push(status);
        await p.send();
        assert.equal(p.step(),'pick');
        assert.equal(p.ui.retryLink.hidden,false);
        assert.equal(p.ui.send.disabled,true);
        await p.poll('');
        await p.poll('');
        assert.match(p.ui.connection.textContent,/таймер/);
        await p.poll('review 1 0');
        assert.equal(p.step(),'done');
        assert.equal(p.ui.retryLink.hidden,true);
        assert.equal(p.ui.photo.width,1);
        assert.equal(p.requests.length,1);
        await p.poll('preview 2 42');
        await expectRejected(p,{},'same picture after acknowledgement loss');
    }
});

test('lost acknowledgement can skip review without reusing either photo',async()=>{
    const p=await page(undefined,'en-US','base 1 0 seq 2 2 1');
    p.load(closeup(reference));
    p.load(closeup(target));
    p.replies.push(0);
    await p.send();
    await p.poll('preview 2 72 seq 2 2 1');
    p.load(closeup(reference));
    assert.equal(p.step(),'retry');
    p.load(closeup(reference,{gray:[129,130,132]}));
    p.load(closeup(target));
    assert.equal(p.step(),'retry');
    assert.match(p.ui.message.textContent,/already/);
    assert.equal(p.requests.length,1);
});

test('reset during a lost acknowledgement remembers the posted images, not an unsent replacement',async()=>{
    const p=await page(undefined,'en-US','base 1 0 seq 2 2 1');
    p.load(closeup(reference));
    p.load(closeup(target));
    p.replies.push(0);
    await p.send();
    p.ui.reset.onclick();
    const unsent=closeup(target,{gray:[126,130,132]});
    p.load(unsent);
    assert.equal(p.ui.send.disabled,true);
    await p.poll('preview 2 88 seq 2 2 1');
    p.load(closeup(reference));
    assert.equal(p.step(),'retry');
    assert.match(p.ui.message.textContent,/already/);
    p.load(closeup(reference,{gray:[125,127,129]}));
    p.load(closeup(target));
    assert.equal(p.step(),'retry');
    p.load(unsent);
    assert.equal(p.step(),'pick');
    assert.equal(p.requests.length,1);
});

test('a stalled preview clock blocks sending until the PC confirms the active step',async()=>{
    for(const stage of ['preview','retrytarget','retryref']){
        const p=await page(undefined,'en-US',stage+' 2 5 seq 2 2 1');
        p.load(closeup(reference));
        p.load(closeup(target));
        assert.equal(p.step(),'pick');
        p.advance(3000);
        p.ui.en.onclick();
        assert.match(p.ui.count.textContent,/2 s$/);
        p.advance(2500);
        const checking=p.send();
        assert.equal(p.ui.count.hidden,true);
        assert.equal(p.ui.send.hidden,true);
        assert.match(p.ui.heading.textContent,/checking/i);
        assert.equal(p.requests.length,0);
        await checking;
        assert.equal(p.phases.length,2,'check the PC instead of posting');
        assert.equal(p.requests.length,0);
        await p.poll('timeout 2 0 seq 2 2 1');
        expectPcAction(p,'timeout');
        await p.send();
        assert.equal(p.requests.length,0);
    }
});

test('a stale retry request cannot inherit readings after the original timer elapsed',async()=>{
    const p=await page(undefined,'en-US','preview 2 21 seq 2 2 1');
    p.load(closeup(reference));
    p.load(closeup(target));
    p.replies.push(0);
    await p.send();
    p.advance(22000);
    await p.poll('retrytarget 3 17 seq 2 2 1');
    assert.equal(p.ui.readings.hidden,true);
    assert.equal(p.ui.files.hidden,true);
    assert.equal(p.ui.count.hidden,true);
    assert.equal(p.requests.length,1);
});

test('delayed polls, one-screen retries and confirmation share the first preview deadline',async()=>{
    const p=await page(undefined,'en-US','preview 2 30 seq 2 2 1');
    p.advance(12000);
    await p.poll('preview 2 28 seq 2 2 1');
    assert.match(p.ui.count.textContent,/18 s$/);
    p.load(closeup(reference));
    p.load(closeup(target));
    await p.send();
    await p.poll('wait 2 0 seq 2 2 1');
    p.advance(4000);
    await p.poll('retryref 3 25 seq 2 2 1');
    assert.match(p.ui.count.textContent,/14 s$/);
    p.load(closeup(reference,{gray:[125,130,133]}));
    await p.send();
    p.advance(6000);
    await p.poll('confirm 3 20 seq 2 2 1');
    assert.match(p.ui.count.textContent,/8 s$/);
    assert.equal(p.ui.count.dataset.urgent,'true');
    await p.poll('saved 3 0 seq 2 2 1');
    await p.poll('base 4 0 seq 2 2 1');
    await p.poll('preview 5 90 seq 2 2 1');
    assert.match(p.ui.count.textContent,/90 s$/);
});

test('expiry while the camera is open hides the picker until a fresh PC response',async()=>{
    const p=await page(undefined,'en-US','preview 2 3 seq 2 2 1');
    p.load(closeup(reference));
    p.advance(4500);
    p.load(closeup(target));
    assert.equal(p.ui.files.hidden,true);
    assert.equal(p.ui.send.hidden,true);
    assert.equal(p.ui.focus.hidden,true);
    assert.equal(p.ui.photo.width,1);
    assert.equal(p.requests.length,0);
    assert.equal(p.phases.length,2);
});

test('returning from the camera rechecks the step before sending and ignores pre-camera replies',async()=>{
    const p=await page(undefined,'en-US','base 1 0 seq 2 2 1');
    p.load(closeup(reference));
    p.load(closeup(target));
    const prior=p.poll('base 1 0 seq 2 2 1');
    p.document.hidden=true;
    p.events.visibilitychange();
    assert.equal(p.phases.at(-1).signal.aborted,true);
    await prior;
    assert.equal(p.timers.size,0);
    p.document.hidden=false;
    const resume=p.events.visibilitychange();
    assert.equal(p.ui.send.disabled,true);
    await Promise.all([p.send(),resume]);
    assert.equal(p.ui.send.disabled,false);
    assert.equal(p.requests.length,0);
    const posting=p.send();
    p.document.hidden=true;
    p.events.visibilitychange();
    await posting;
    assert.equal(p.requests.length,1);
    assert.equal(p.requests[0].options.signal.aborted,false);
    assert.equal(p.timers.size,0);
});

test('a transient server error can retry the original sample once with explicit consent', async () => {
    const p=await page();
    p.load();
    p.replies.push(503);
    await p.send();
    await p.ui.retryLink.onclick();
    expectPair(p,'feedback restored');
    assert.equal(p.requests.length,1);
    assert.equal(p.ui.send.textContent,'Send again');
    await p.send();
    assert.equal(p.requests.length,2);
    assert.equal(p.requests[1].options.body,expected);
    assert.equal(p.step(),'done');

    const preview=await page(undefined,'en-US','preview 7 41 seq 2 2 1');
    preview.load(closeup(reference));
    preview.load(closeup(target));
    preview.replies.push(503);
    await preview.send();
    assert.equal(preview.ui.send.disabled,true);
    await preview.poll('preview 7 33 seq 2 2 1');
    assert.equal(preview.requests.length,1);
    assert.equal(preview.ui.send.disabled,false);
    await preview.send();
    assert.equal(preview.requests.length,2);
    assert.equal(preview.requests[1].options.body,expected);
    assert.ok(preview.requests[0].options.headers['X-LumaPair-Attempt']!==
        preview.requests[1].options.headers['X-LumaPair-Attempt']);
    await preview.poll('retrytarget 8 23 seq 2 2 1');
    assert.deepEqual(preview.ui.summary.textContent.match(/№\d+/g),['№1']);
    assert.match(preview.ui.frameLabel.textContent,/№2/);
});

test('timer follows the shorter PC lifetime and resumes after the Android camera', async () => {
    const p=await page();
    await p.poll('base 1 0','53');
    assert.match(p.ui.linkTime.textContent,/0:53/);
    p.document.hidden=true;
    p.events.visibilitychange();
    assert.equal(p.timers.size,0);
    p.document.hidden=false;
    await p.events.online();
    assert.equal(p.timers.size,1);
    p.load({},p.ui.capture);
    await p.poll('base 1 0','600');
    assert.equal(p.ui.linkTime.dataset.urgent,'true');
    expectPair(p,'resume after camera');
    await p.poll('preview 2 40','45');
    assert.equal(p.ui.linkTime.hidden,true);
    assert.equal(p.ui.count.hidden,false);
    assert.equal(p.requests.length,0);
});

test('leaving the page aborts a pending request and ignores its late success', async () => {
    const p = await page();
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

test('two distinct PC rounds drive the capture controls, countdown and final result', async () => {
    const p = await page(undefined, 'ru-RU');
    assert.equal(p.phases.length, 1);
    p.load();
    await p.poll('base 1 0');
    expectPair(p, 'polling preserves the preview');
    assert.equal(p.requests.length, 0);
    await p.send();
    for (const phase of ['review 1 0', 'wait 1 0']) {
        await p.poll(phase);
        if(phase.startsWith('review'))assert.match(p.ui.hint.textContent,/90/);
        assert.equal(p.ui.files.hidden, true);
        assert.equal(p.ui.count.hidden, true);
        p.load();
        assert.equal(p.step(), 'done');
    }
    await p.poll('preview 2 43');
    assert.equal(p.step(), 'start');
    assert.equal(p.ui.files.hidden, false);
    assert.match(p.ui.count.textContent, /43 с/);
    assert.equal(p.ui.count.hidden, false);
    await expectRejected(p, { lastModified: p.now() - 120000 }, 'old gallery photo', { decoded: false });
    assert.match(p.ui.message.textContent, /предыдущему/);
    p.load({ markers: [reference, { ...target, gray: reference.gray }] });
    await p.poll('preview 2 9');
    expectPair(p, 'time remaining');
    assert.equal(p.ui.count.dataset.urgent, 'true');
    await p.send();
    await p.poll('confirm 2 6');
    assert.match(p.ui.heading.textContent, /ближе/);
    assert.equal(p.ui.files.hidden, true);
    await p.poll('saved 2 0');
    assert.match(p.ui.heading.textContent, /сохранены/);
    assert.equal(p.requests.length, 2);
    assert.deepEqual(p.requests.map(r => r.options.headers['X-LumaPair-Round']), ['1', '2']);
    for (const req of p.phases) {
        assert.equal(req.method, 'GET');
        assert.equal(req.body, undefined);
        assert.equal(req.credentials, 'omit');
        assert.deepEqual({ ...req.headers }, { 'X-LumaPair': token });
    }
});

test('a picker opened before a PC restart cannot supply the next comparison', async () => {
    const p = await page();
    const input = p.ui.capture;
    input.onclick({ currentTarget: input });
    await p.poll('preview 2 7');
    await p.poll('timeout 2 0');
    await p.poll('base 3 0');
    input.onchange({ target: { dataset: input.dataset, files: [{ type: 'image/jpeg', size: 100 }] } });
    assert.equal(p.step(), 'retry');
    assert.match(p.ui.message.textContent, /earlier/);
    assert.equal(p.ui.photo.width, 1);
    p.load({ name: 'camera.JPG', type: '' });
    expectPair(p, 'gallery supplying only the file extension');
    await p.poll('review 3 0');
    assert.equal(p.ui.photo.width, 1);
    await p.send();
    assert.equal(p.requests.length, 0);
});

test('a lost stage reply preserves the image, a completed preview discards it', async () => {
    const p = await page();
    await p.poll('preview 2 30');
    p.load();
    for (const bad of ['', 'base 0 0', 'preview 2 0', 'unrecognized', 'preview 2 91', 'confirm 2 91', 'timeout 2 1',
        'unlock 2 1 seq 2 2 1', 'locked 2 1 seq 3 2 1', 'unlock 2 0', 'locked 2 0 seq 2 3 1',
        'retryref 3 32', 'retrytarget 3 0 seq 2 2 1', 'retryref 3 91 seq 2 2 1', 'retrytarget 3 10 seq 3 4 1']) {
        await p.poll(bad);
        assert.equal(p.ui.connection.hidden, false);
        assert.equal(p.ui.count.hidden, true);
        assert.equal(p.step(), 'pick');
    }
    await p.poll('preview 2 5');
    assert.equal(p.ui.connection.hidden, true);
    expectPair(p, 'reconnected to the same preview');
    for (const stage of ['ended',...finalStages]) {
        await p.poll(stage + ' 2 0');
        assert.equal(p.ui.send.hidden, true);
        assert.equal(p.ui.files.hidden, true);
        assert.equal(p.ui.count.hidden, true);
        assert.equal(p.ui.photo.width, 1);
        await p.send();
        assert.equal(p.requests.length, 0);
    }
    p.events.pagehide();
    assert.equal(p.timers.size, 0);
});

test('a stationary camera sees a changed target between two former fingerprint rows', async () => {
    const p = await page();
    // With 720 rows, the old line sampler hit rows 317 and 360. The only
    // change is inside a small target strictly between them.
    const small = { ...target, scale: 0.42, y: 339 };
    p.load({ height: 720, markers: [reference, small] });
    expectPair(p);
    await p.send();
    await p.poll('preview 2 44');
    p.load({ height: 720, markers: [reference, { ...small, gray: [135, 128, 125] }] });
    expectPair(p);
    await p.send();
    assert.equal(p.requests.length, 2);
    assert.equal(p.requests[1].options.body, '127,129,131,135,128,125');
});
