'use strict';
// Optional headless lab. Playwright must be available locally. The browser
// is isolated and receives only generated pixels and stubbed responses.
const path=require('node:path'), fs=require('node:fs'), assert=require('node:assert/strict');
const {chromium}=require('playwright');
const argv=process.argv.slice(2);
const html=fs.readFileSync(path.resolve(__dirname,'../src/UI/PhoneMatch.html'),'utf8');
const token='0123456789abcdef'.repeat(2), base='http://127.0.0.1:62987/';
const ref={x:510,y:810,w:100,h:100,angle:0,edge:'#ff1060',gray:[119,128,137]};
const adj={x:1362,y:666,w:100,h:100,angle:0,edge:'#00f5d0',gray:[137,127,117]};
const near={...ref,w:86,h:75,angle:8,shear:.09,px:.085,py:-.035};
const far={...adj,w:57,h:46,angle:-10,shear:-.08,px:-.12,py:.05};
const invalid='reject', probe='probe', valid='ready';
const shot=(name,left={},right={},options={})=>({name,expected:valid,
  tiles:[{...ref,...left},{...adj,...right}],...options});
const cases=[
  shot('neutral-128',{gray:[128,128,128]},{gray:[128,128,128]}),
  shot('different-rgb'),
  shot('reply-lost-after-accept',{},{},{lostAck:true}),
  shot('server-temporarily-offline',{},{},{busyOnce:true}),
  shot('user-angle',near,far),
  shot('user-angle-upside-down',near,far,{turn:180}),
  shot('portrait-90',near,far,{turn:90}),
  shot('portrait-270',near,far,{turn:270}),
  shot('vertical-monitors',{...near,x:680,y:625,tall:true},{...far,x:1200,y:788,tall:true}),
  shot('stacked-monitors',{...near,x:1010,y:377},{...far,x:900,y:1040}),
  shot('swapped-monitors',{...near,x:1440,y:725},{...far,x:515,y:685}),
  shot('keystone',{w:152,h:118,angle:19,shear:.22,px:.19,py:-.12},{w:132,h:172,angle:-23,shear:-.12,px:-.14,py:.16}),
  shot('unequal-sizes',{w:235,h:180,angle:-6},{w:64,h:63,angle:10}),
  shot('full-res-camera',near,far,{turn:180,scale:2,jpeg:.92,tol:4}),
  shot('tinted-desk-shadow',{x:1605,y:895,w:493,h:476,angle:-2},{x:424,y:593,w:748,h:704,angle:-3},
    {desk:'night',shadow:true,jpeg:.91,tol:4}),
  shot('tinted-desk-shadow-portrait',near,far,{desk:'night',shadow:true,turn:90,scale:2,jpeg:.88,tol:5}),
  shot('tinted-desk-no-turquoise',near,{skip:true},{desk:'night',shadow:true,jpeg:.93,expected:invalid}),
  shot('color-cast-warm',{...near,edge:'#f73d58',gray:[135,128,117]},{...far,edge:'#2dd8a4',gray:[150,128,111]},{jpeg:.92,tol:4}),
  shot('color-cast-cool',{...near,edge:'#df3176',gray:[112,124,140]},{...far,edge:'#20c7df',gray:[129,126,131]},{jpeg:.93,tol:4}),
  shot('dim-edges',{edge:'#8f1443',gray:[74,79,87]},{edge:'#0a8675',gray:[88,80,73]}),
  shot('bright-edges',{edge:'#ff528d',gray:[166,178,193]},{edge:'#55ffdf',gray:[187,179,167]}),
  shot('bright-and-dim',{edge:'#ff4f85'},{edge:'#0d9689'}),
  shot('clutter',near,far,{clutter:true,jpeg:.94,tol:4}),
  shot('no-targets',{},{},{tiles:[],clutter:true,expected:invalid}),
  shot('only-reference',{},{},{tiles:[near],expected:invalid}),
  shot('only-adjusted',{},{},{tiles:[far],expected:invalid}),
  shot('two-reference-colors',{},{edge:ref.edge},{expected:invalid}),
  shot('two-adjusted-colors',{edge:adj.edge},{},{expected:invalid}),
  shot('wrong-edge-color',{edge:'#7f65e5'},{},{expected:invalid}),
  shot('solid-patches',{solid:true},{solid:true},{expected:invalid}),
  shot('non-neutral-center',{},{gray:[168,42,115]},{expected:invalid}),
  shot('clipped-center',{gray:[255,255,255]},{},{expected:invalid}),
  shot('dark-center',{gray:[4,5,6]},{},{expected:invalid}),
  shot('mismatched-grays',{gray:[59,59,59]},{gray:[175,175,175]},{expected:invalid}),
  shot('noisy-center',{noise:true},{},{expected:invalid}),
  shot('cropped-half-edge',{x:1},{},{expected:invalid}),
  shot('missing-frame-side',{open:true},{},{expected:invalid}),
  shot('tiny-32x27',{...near,w:32,h:27},{...far,w:33,h:28},{expected:probe}),
  shot('tiny-jpeg',{...near,w:32,h:27},{...far,w:33,h:28},{jpeg:.82,tol:6,expected:probe}),
  shot('roll-45',{w:120,h:120,angle:45},{w:105,h:105,angle:44},{expected:probe}),
  shot('dim-weak-cast',{edge:'#702944'},{edge:'#28736d'},{expected:probe}),
  shot('no-black-gap',{gap:false},{gap:false},{expected:probe}),
  shot('two-refs-one-target',{},{},{tiles:[{...near,x:390},{...near,x:930,gray:[145,134,119]},far],expected:probe}),
  shot('two-targets-one-ref',{},{},{tiles:[near,{...far,x:930,gray:[110,127,139]},{...far,x:1520}],expected:probe}),
  // Camera and lighting variants. Probes report the boundary of usable photos.
  shot('highlights-pink-cyan',{edge:'#ff84a3'},{edge:'#63fff4'},{jpeg:.94,tol:4}),
  shot('highlights-pastel',{...near,edge:'#ffb3ca'},{...far,edge:'#a6fff4'},{jpeg:.91,tol:4,expected:probe}),
  shot('highlights-clipped',{edge:'#ffffff'},{edge:'#ffffff'},{jpeg:.90,expected:invalid}),
  shot('weak-color',{edge:'#a85170'},{edge:'#529d8d'},{jpeg:.90,tol:4,expected:probe}),
  shot('monochrome-camera',near,far,{camera:{sat:0},jpeg:.92,expected:invalid}),
  shot('lens-soft',near,far,{camera:{blur:1.2},jpeg:.85,tol:5}),
  shot('lens-out-of-focus',near,far,{camera:{blur:3.2},jpeg:.83,tol:6,expected:probe}),
  shot('lens-extreme-blur',near,far,{camera:{blur:14},jpeg:.84,expected:invalid}),
  shot('uneven-light',near,far,{camera:{gradient:.32},jpeg:.9,tol:4}),
  shot('uneven-light-vertical',near,far,{turn:90,camera:{gradient:-.28},jpeg:.88,tol:4}),
  shot('uneven-light-extreme',near,far,{camera:{gradient:.98},jpeg:.91,expected:invalid}),
  shot('glare-moderate',{glare:.17},{},{jpeg:.93,tol:8,expected:invalid}),
  shot('glare-offset',{},{glare:.55,glareOffset:.13},{jpeg:.95,tol:10,expected:probe}),
  shot('glare-strong',{glare:.995},{},{jpeg:.95,expected:invalid}),
  shot('glare-both-centers',{glare:.99},{glare:.99},{jpeg:.96,expected:invalid}),
  shot('tilt-sharp',{w:152,h:68,angle:-28,shear:.45,px:.29,py:-.22},{w:90,h:158,angle:27,shear:-.35,px:-.24,py:.21},{jpeg:.88,tol:5,expected:probe}),
  shot('tilt-grazing',{w:166,h:39,angle:16,shear:.33,px:.19},{w:48,h:162,angle:-14,py:.27},{jpeg:.87,tol:6,expected:probe}),
  shot('faded-camera',near,far,{camera:{sat:.60,fog:.12},jpeg:.91,tol:5}),
  shot('faded-phone-portrait',near,far,{turn:270,camera:{sat:.38,fog:.22,blur:.8},jpeg:.79,tol:6,expected:probe}),
  shot('jpeg-low-quality',near,far,{jpeg:.45,tol:10,expected:probe}),
  shot('jpeg-messenger',{...near,w:47,h:43},{...far,w:42,h:39},{jpeg:.6,camera:{blur:.65,sat:.85},turn:180,tol:9,expected:probe}),
  shot('wb-incandescent',near,far,{camera:{wb:[1.09,1,.90]},jpeg:.94,tol:4}),
  shot('wb-daylight',near,far,{camera:{wb:[.9,1,1.1]},jpeg:.94,tol:4}),
  shot('wb-extreme',{},{},{camera:{wb:[1.45,1,.61]},jpeg:.95,expected:invalid}),
  shot('wb-faded-low-light',near,far,{camera:{wb:[1.06,1,.92],gain:.69,sat:.63,blur:.85,fog:.07},jpeg:.74,tol:7,expected:probe}),
  // Additional boundaries. The original 64 can still be run by excluding "edgecase-".
  shot('edgecase-glare-light',{glare:.075},{},{jpeg:.96,tol:5,expected:invalid}),
  shot('edgecase-glare-weak',{glare:.12},{},{jpeg:.96,tol:5,expected:invalid}),
  shot('edgecase-glare-stronger',{glare:.24},{},{jpeg:.96,expected:invalid}),
  shot('edgecase-glare-adjusted',{},{glare:.18},{jpeg:.95,turn:180,expected:invalid}),
  shot('edgecase-glare-both',{glare:.2},{glare:.2},{jpeg:.95,turn:90,expected:invalid}),
  shot('edgecase-glare-skew',{...near,glare:.2},far,{jpeg:.9,expected:probe,tol:6}),
  shot('edgecase-glare-tiny',{...near,w:35,h:29,glare:.25},{...far,w:32,h:30},{jpeg:.88,expected:probe,tol:12}),
  shot('edgecase-glare-offset',{},{glare:.35,glareOffset:.12},{jpeg:.94,expected:invalid}),
  shot('edgecase-dark-both',{gray:[11,12,13]},{gray:[13,12,11]},{jpeg:.9,expected:invalid}),
  shot('edgecase-white-both',{gray:[249,249,249]},{gray:[248,249,250]},{jpeg:.95,expected:invalid}),
  shot('edgecase-dark-valid',{gray:[45,47,49]},{gray:[49,47,45]},{jpeg:.96,tol:4,expected:probe}),
  shot('edgecase-bright-valid',{gray:[226,228,230]},{gray:[231,229,227]},{jpeg:.95,tol:4,expected:probe}),
  shot('edgecase-low-jpeg-blur',near,far,{camera:{blur:1.9,sat:.65,fog:.11},jpeg:.55,turn:270,expected:probe,tol:7}),
  shot('edgecase-tiny-low-light',{...near,w:34,h:31},{...far,w:33,h:34},{camera:{gain:.65,sat:.48,fog:.12},jpeg:.76,turn:90,expected:probe,tol:8}),
  // Synthetic desk, wallpaper and phone-camera challenges. All target centers are unoccluded.
  shot('desk-stripe-pink',{stripe:'right'},{},{desk:'sunset'}),
  shot('desk-stripe-cyan',near,{...far,stripe:'diagonal'},{desk:'waves',jpeg:.9,tol:5}),
  shot('desk-stripe-both',{...near,stripe:'left'},{...far,stripe:'right'},{desk:'waves',turn:180,jpeg:.86,tol:5}),
  shot('desk-stripe-vertical',{stripe:'down'},{angle:8},{desk:'sunset',turn:90,jpeg:.9,tol:5}),
  shot('desk-adjacent-pink',{...near,object:'disk'},far,{desk:'sunset',jpeg:.89,tol:4}),
  shot('desk-adjacent-cyan',near,{...far,object:'block'},{desk:'waves',jpeg:.9,tol:4}),
  shot('desk-adjacent-both',{object:'block'},{object:'disk'},{desk:'waves',jpeg:.8,turn:270,tol:6}),
  shot('desk-gap-top',{gapTop:4},{},{desk:'sunset',jpeg:.85,tol:4}),
  shot('desk-gap-right',near,{...far,gapRight:7},{desk:'waves',jpeg:.71,tol:6}),
  shot('desk-gap-both',{...near,gapTop:6},{...far,gapRight:6},{desk:'waves',jpeg:.8,tol:5}),
  shot('desk-corner-small',{corner:12},{},{desk:'sunset',jpeg:.85,tol:4}),
  shot('desk-corner-both',{...near,corner:16},{...far,corner:15},{desk:'waves',turn:180,jpeg:.8,tol:5}),
  shot('desk-corner-tooltip',{...near,corner:19},far,{desk:'sunset',jpeg:.89,tol:5}),
  shot('desk-steep-oblique',{w:73,h:151,angle:23,shear:.21,px:.13,py:-.12},{w:142,h:78,angle:-18,shear:-.29,px:-.11,py:.18},{desk:'waves',jpeg:.91,tol:5}),
  shot('desk-steep-portrait',{w:42,h:119,angle:17,shear:.31,px:.13,py:-.08},{w:171,h:62,angle:-18,shear:-.29,px:-.11,py:.18},{desk:'sunset',turn:90,jpeg:.83,tol:7,expected:probe}),
  shot('desk-mini-30px',{...near,w:31,h:30},{...far,w:32,h:29},{desk:'waves',jpeg:.89,tol:6}),
  shot('desk-mini-22px',{...near,w:23,h:21},{...far,w:24,h:20},{desk:'sunset',jpeg:.8,tol:9,expected:probe}),
  shot('desk-white-clipped',{white:true},{white:true},{desk:'sunset',jpeg:.9,tol:4}),
  shot('desk-white-bright-tilt',{...near,white:true},{...far,white:true},{desk:'waves',jpeg:.86,camera:{gain:1.24,blur:.9},tol:5}),
  shot('desk-dusk',near,far,{desk:'night',jpeg:.85,camera:{gain:.55,sat:.83,noise:3},tol:5}),
  shot('desk-dusk-noisy',near,far,{desk:'night',turn:90,jpeg:.77,camera:{gain:.54,sat:.71,noise:6,blur:.9,wb:[1.08,1,.94]},tol:7}),
  shot('desk-dusk-mixed',{...near,white:true},{...far,white:true},{desk:'night',jpeg:.83,camera:{gain:.52,sat:.7,noise:4,gradient:.23},tol:6}),
  shot('desk-corner-stripe',{...near,corner:14,stripe:'left'},{...far,stripe:'right',gapTop:5},{desk:'waves',jpeg:.83,tol:5,expected:probe}),
  shot('desk-mini-imperfect',{...near,w:36,h:33,stripe:'left'},{...far,w:32,h:34,corner:13},{desk:'night',jpeg:.77,tol:9,expected:probe}),
  // Negative controls: ordinary desktops, colored illustrations, fake UI panels and non-chart posters.
  shot('control-desktop-sunset',{skip:true},{skip:true},{desk:'sunset',jpeg:.89,expected:invalid}),
  shot('control-desktop-waves',{skip:true},{skip:true},{desk:'waves',jpeg:.83,turn:90,expected:invalid}),
  shot('control-desktop-night',{skip:true},{skip:true},{desk:'night',camera:{gain:.64,noise:3},jpeg:.85,expected:invalid}),
  shot('control-desktop-clutter',{skip:true},{skip:true},{desk:'waves',clutter:true,jpeg:.81,expected:invalid}),
  shot('control-two-flat-frames',{gap:false},{gap:false},{desk:'waves',jpeg:.94,expected:invalid}),
  shot('control-flat-frames-tilted',{...near,gap:false},{...far,gap:false},{desk:'sunset',jpeg:.82,expected:invalid}),
  shot('control-two-thin-frames',{poster:'thin'},{poster:'thin'},{desk:'waves',expected:invalid}),
  shot('control-two-posters',{poster:'sun'},{poster:'waves'},{desk:'sunset',jpeg:.85,expected:invalid}),
  shot('control-portrait-poster',{...near,poster:'waves'},{...far,poster:'sun'},{desk:'waves',turn:90,jpeg:.81,expected:invalid}),
  shot('control-posters-at-night',{poster:'waves'},{poster:'sun'},{desk:'night',camera:{gain:.67,noise:3},jpeg:.79,expected:invalid}),
  shot('control-colorful-borders',{poster:'multi'},{poster:'multi'},{desk:'sunset',jpeg:.9,expected:invalid}),
  shot('control-pastel-advert',{poster:'banner'},{poster:'banner'},{desk:'waves',jpeg:.88,expected:invalid}),
  shot('control-poster-abstract',{poster:'mosaic'},{poster:'mosaic'},{desk:'waves',jpeg:.89,expected:invalid}),
  shot('control-no-moat-white',{white:true,gap:false},{white:true,gap:false},{desk:'sunset',jpeg:.78,expected:invalid}),
  shot('control-single-poster-left',{poster:'sun'},far,{desk:'waves',jpeg:.91,expected:invalid}),
  shot('control-single-poster-right',near,{poster:'waves'},{desk:'sunset',jpeg:.88,expected:invalid}),
  shot('control-single-flat-left',{gap:false},{},{desk:'night',jpeg:.9,expected:invalid}),
  shot('control-single-flat-right',{},{gap:false},{desk:'waves',jpeg:.9,expected:invalid}),
  {name:'seq-pair',screens:2},
  {name:'seq-wrong-screen-retry',screens:2,wrong:true},
  {name:'seq-retake',screens:2,retake:true},
  {name:'seq-three-preview',screens:3},
  {name:'seq-close-gradient',screens:2,close:{slope:1}},
  {name:'seq-close-moire',screens:2,close:{slope:1,moire:13,pwm:19}},
  {name:'seq-close-scan',screens:2,close:{slope:1,pwm:24}},
  {name:'seq-close-glare',screens:2,close:{slope:1,glare:.53},reject:true},
  {name:'seq-close-shadow',screens:2,close:{slope:1,shade:57},reject:true},
  {name:'seq-outcomes',screens:2,outcomes:true},
  {name:'seq-mode',screens:3,mode:true},
  {name:'seq-ready-ru',screens:2,readyPair:true,locale:'ru-RU'},
  {name:'seq-review-renewal',screens:2,renew:true,locale:'ru-RU'},
  {name:'seq-lost-ack',screens:2,lostAck:true},
  {name:'seq-retryref',screens:3,redo:'retryref',retryLost:true,locale:'ru-RU'},
  {name:'seq-retrytarget',screens:3,redo:'retrytarget',locale:'en-US'},
  {name:'seq-retry-rejoin',screens:3,redo:'retrytarget',rejoin:true,locale:'ru-RU'}
];
// The monitor and each projected target are drawn independently. A 100-unit
// square contains nested 76-unit black and 60-unit neutral squares.
async function render(s){
  const c=document.createElement('canvas'),p=c.getContext('2d'),scale=s.scale||1,turn=s.turn||0;
  const wide=turn%180===0;
  c.width=scale*(wide?1920:1440);c.height=scale*(wide?1440:1920);
  p.translate(c.width/2,c.height/2);p.scale(scale,scale);p.rotate(turn*Math.PI/180);p.translate(-960,-720);
  const sky=p.createLinearGradient(0,0,1100,1440);sky.addColorStop(0,'#84848c');sky.addColorStop(1,'#292527');
  p.fillStyle=sky;p.fillRect(0,0,1920,1440);
  p.fillStyle='#514032';p.fillRect(0,1050,1920,390);
  if(s.desk){
    const room=p.createLinearGradient(0,0,1770,880);
    room.addColorStop(0,s.desk==='night'?'#0a0d1c':'#adb9bd');
    room.addColorStop(1,s.desk==='night'?'#362615':'#534952');
    p.fillStyle=room;p.fillRect(0,0,1920,1120);
    const wood=p.createLinearGradient(0,1120,0,1440);
    wood.addColorStop(0,s.desk==='night'?'#181316':'#6f5042');
    wood.addColorStop(1,s.desk==='night'?'#30232e':'#956247');
    p.fillStyle=wood;p.fillRect(0,1120,1920,320);
    p.save();p.translate(895,1210);p.rotate(-.09);
    p.fillStyle='#20212a';p.fillRect(-280,-74,560,148);
    for(let i=0;i<15;i++)for(let j=0;j<4;j++){
      p.fillStyle='#444655';p.fillRect(i*36-270,j*35-67,32,30);
      p.fillStyle='#d7d7d7';p.fillRect(i*36-263,j*35-60,5,3);
    }
    p.restore();
  }
  function wallpaper(sw,sh){
    p.save();p.translate(-sw/2,-sh*.62);
    p.beginPath();p.rect(0,0,sw,sh);p.clip();
    const gradient=p.createLinearGradient(0,0,sw*.5,sh);
    const sunset=s.desk==='sunset',night=s.desk==='night';
    gradient.addColorStop(0,sunset?'#cc347e':night?'#13092c':'#1c517e');
    gradient.addColorStop(.6,sunset?'#ffc37b':night?'#343871':'#04e1c7');
    gradient.addColorStop(1,sunset?'#902f72':'#113248');
    p.fillStyle=gradient;p.fillRect(0,0,sw,sh);
    p.fillStyle=sunset?'#ff1060':night?'#b094de':'#00f5d0';
    p.beginPath();p.arc(sw*.76,sh*.27,sh*.20,0,Math.PI*2);p.fill();
    for(let i=0;i<4;i++){
      p.fillStyle=(sunset?['#c6347b','#e41561','#642052','#342343']:['#1b8fb0','#00f5d0','#345485','#172029'])[i];
      const y=sh*(.53+.11*i);
      p.beginPath();p.moveTo(0,y);
      p.bezierCurveTo(.24*sw,y-sh*.5,.62*sw,y+sh*.42,sw,y-sh*.05);
      p.lineTo(sw,sh);p.lineTo(0,sh);p.fill();
    }
    p.fillStyle='#101935cd';p.fillRect(0,sh-19,sw,19);
    for(let i=0;i<9;i++){
      p.fillStyle=['#ff1060','#00f5d0','#00afff','#ffcc22'][i%4];
      p.fillRect(sw*.5-75+i*17,sh-15,11,11);
    }
    p.restore();
  }
  function surface(t){
    const sw=t.tall?370:Math.max(450,Math.min(t.w*5.8,765)),sh=t.tall?816:Math.max(265,Math.min(t.h*3.6,438));
    p.save();p.translate(t.x,t.y);p.rotate(t.angle*Math.PI/180);p.transform(1,0,t.shear||0,1,0,0);
    p.fillStyle='#252525';p.fillRect(-22,sh*.38,44,60);
    p.fillRect(-110,sh*.38+60,220,15);
    p.fillStyle='#101010';p.fillRect(-sw/2-10,-sh*.62-10,sw+20,sh+20);
    p.fillStyle='#242424';p.fillRect(-sw/2,-sh*.62,sw,sh);
    p.fillStyle='#d9d9d9';p.fillRect(-sw*.32,-sh*.54,sw*.64,sh*.19);
    p.fillStyle='#666';p.fillRect(-sw*.17,-sh*.31,sw*.34,4);
    if(s.desk){
      wallpaper(sw,sh);
      if(!t.skip&&!t.poster){
        const pad=t.stripe||t.object?1:15;
        p.fillStyle=t.white?'#fff':'#202022';
        p.fillRect(-t.w*.5-pad,-t.h*.5-pad,t.w+pad*2,t.h+pad*2);
      }
    }
    p.restore();
  }
  function target(t){
    if(t.skip)return;
    p.save();p.translate(t.x,t.y);p.rotate(t.angle*Math.PI/180);p.transform(1,0,t.shear||0,1,0,0);
    function box(color,l,t0,r,b){
      p.fillStyle=color;p.beginPath();
      for(const [x,y] of [[l,t0],[r,t0],[r,b],[l,b]]){
        const d=100+x*(t.px||0)+y*(t.py||0);
        p.lineTo(x*t.w/d,y*t.h/d);
      }
      p.closePath();p.fill();
    }
    if(t.stripe){
      p.strokeStyle=t.edge;p.lineWidth=Math.max(4,.084*t.h);p.lineCap='round';
      const [x,y]=({right:[1.95,.19],left:[-1.98,-.06],down:[.15,1.63],diagonal:[1.93,-1.06]})[t.stripe];
      p.beginPath();p.moveTo(0,0);p.lineTo(t.w*x,t.h*y);p.stroke();
    }
    if(t.object){
      p.fillStyle=t.edge;
      if(t.object==='disk'){p.beginPath();p.arc(-.87*t.w,.03*t.h,.48*t.w,0,Math.PI*2);p.fill();}
      else p.fillRect(.40*t.w,-.30*t.h,.72*t.w,.71*t.h);
    }
    box(t.edge,-50,-50,50,50);
    if(t.poster){
      const inset=t.poster==='thin'?46:38;
      box(t.poster==='thin'?'#909090':'#efcc72',-inset,-inset,inset,inset);
      if(t.poster==='multi'){
        box('#ff7833',-50,-50,50,-38);box('#6146f5',-50,38,50,50);
        box('#7f8183',-38,-38,38,38);
      }else if(t.poster==='waves'||t.poster==='sun'){
        p.fillStyle=t.poster==='sun'?'#d42d45':'#168bc3';
        p.beginPath();p.arc(.08*t.w,-.08*t.h,.22*Math.min(t.w,t.h),0,Math.PI*2);p.fill();
        box('#d35a3a',-38,19,38,38);box('#f8e7d5',-28,24,24,27);
      }else if(t.poster==='banner'){
        box('#b2b7b8',-38,-38,38,38);box(t.edge,-36,-32,37,-19);
        box('#ebf1fb',-29,-28,18,-24);box('#f8cf89',-35,21,36,35);
      }else if(t.poster==='mosaic'){
        for(let i=0;i<4;i++)for(let j=0;j<4;j++)
          box(['#f51761','#2656ac','#00efc4','#f6cc2d'][(i+j)%4],-38+19*i,-38+19*j,-20+19*i,-20+19*j);
      }
      p.restore();return;
    }
    if(!t.solid){
      if(t.gap!==false)box('#101010',-38,-38,38,38);
      const n=t.gap===false?38:30;
      box('rgb('+t.gray.join(',')+')',-n,-n,n,n);
      if(t.glare){
        const x=t.w*(t.glareOffset||0),r=Math.min(t.w,t.h)*.28;
        const spot=p.createRadialGradient(x,0,r*.29,x,0,r);
        spot.addColorStop(0,'rgba(255,255,255,'+t.glare+')');
        spot.addColorStop(1,'rgba(255,255,255,0)');
        box(spot,-n,-n,n,n);
      }
      if(t.noise)for(let i=-30;i<30;i+=4)box('#f8f8f8',i,-30,i+2,30);
      if(t.open)box('#242424',-51,-54,51,-37);
      if(t.gapTop)box('#434345',-t.gapTop/2,-51,t.gapTop/2,-37);
      if(t.gapRight)box('#38383b',37,4,51,t.gapRight+4);
      if(t.corner)box('#d8d8db',-52,-52,-50+t.corner,-50+t.corner);
    }
    p.restore();
  }
  for(const t of s.tiles)surface(t);
  if(s.shadow){
    // A small pale spot against a continuous teal surface under the display.
    // JPEG conversion and resampling can give this detail a coloured fringe.
    p.save();p.translate(514,1157);p.rotate(.09);
    p.fillStyle='#112220';p.fillRect(-33,-33,66,66);
    p.fillStyle='#374c3e';p.fillRect(-18,-16,36,32);
    p.restore();
  }
  if(s.clutter){
    for(let i=0;i<24;i++){
      p.fillStyle=['#ff1060','#00f5d0','#dc8121','#555555'][i%4];
      p.fillRect(100+68*i,200+25*(i%2),44,27);
    }
    p.fillStyle='#ff1060';p.fillRect(220,1150,610,16);
    p.fillStyle='#00f5d0';p.fillRect(928,1170,682,20);
  }
  for(const t of s.tiles)target(t);
  const matrix=p.getTransform(),camera=s.camera||{};
  p.resetTransform();
  if(camera.blur){
    const copy=document.createElement('canvas');copy.width=c.width;copy.height=c.height;
    copy.getContext('2d').drawImage(c,0,0);
    p.filter='blur('+(camera.blur*scale)+'px)';p.drawImage(copy,0,0);p.filter='none';
    copy.width=copy.height=1;
  }
  if(s.camera){
    const {wb=[1,1,1],sat=1,gain=1,gradient=0,fog=0,noise=0}=camera;
    let seed=416244;
    const im=p.getImageData(0,0,c.width,c.height),d=im.data;
    for(let y=0,j=0;y<c.height;y++)for(let x=0;x<c.width;x++,j+=4){
      const light=gain*(1+gradient*(x/c.width-.5)),lum=.2126*d[j]+.7152*d[j+1]+.0722*d[j+2];
      for(let k=0;k<3;k++){
        const scatter=noise?noise*(((seed=(Math.imul(seed,1664525)+1013904223)>>>0)/2147483648)-1):0;
        d[j+k]=(lum+(d[j+k]-lum)*sat)*light*wb[k]*(1-fog)+255*fog+scatter;
      }
    }
    p.putImageData(im,0,0);
  }
  if(s.close){
    // A portrait close-up of a display below the centre of the photo.
    // Add smooth illumination falloff, a fine scan pattern and broader
    // moire in camera coordinates. Keep the ideal centre independent of
    // any one sensor pixel. The negative control casts a hard shadow.
    const {slope,moire=0,pwm=0,shade=0}=s.close;
    const {x,y}=s.tiles[0],pt=matrix.transformPoint({x,y});
    const im=p.getImageData(0,0,c.width,c.height),d=im.data;
    for(let y=0,j=0;y<c.height;y++)for(let x=0;x<c.width;x++,j+=4){
      const u=x-pt.x,v=y-pt.y;
      const light=slope*(10*v-5*u)/360+moire*Math.sin(.088*u+.16*v)
        +pwm*Math.sin(.064*u+.73*v)-(u+.18*v<0?shade:0);
      for(let k=0;k<3;k++)d[j+k]+=light;
    }
    p.putImageData(im,0,0);
  }
  // Ground truth comes from the known chart locations, before JPEG encoding.
  const centers=s.tiles.flatMap(t=>{
    const pt=matrix.transformPoint({x:t.x,y:t.y});
    const d=p.getImageData(Math.round(pt.x)-2,Math.round(pt.y)-2,5,5).data;
    return [0,1,2].map(channel=>{
      let sum=0;for(let i=channel;i<d.length;i+=4)sum+=d[i];return Math.round(sum/25);
    });
  });
  const thumb=document.createElement('canvas');thumb.width=16;thumb.height=12;
  const reduced=thumb.getContext('2d');reduced.imageSmoothingQuality='high';
  reduced.drawImage(c,0,0,16,12);
  const pixels=Array.from(reduced.getImageData(0,0,16,12).data);
  const blob=await new Promise(res=>c.toBlob(res,s.jpeg?'image/jpeg':'image/png',s.jpeg));
  const bytes=new Uint8Array(await blob.arrayBuffer());
  let str='';
  for(let i=0;i<bytes.length;i+=16384)str+=String.fromCharCode(...bytes.subarray(i,i+16384));
  return {bytes:btoa(str),centers,pixels};
}
// Each file contains a single large frame. The fake PC receives only the
// numbers, once the user accepts the complete series on the phone.
async function exerciseSequence(page,s,traffic,advance){
  const send=page.locator('#send'),readings=page.locator('#readings');
  const summary=page.locator('#summary');
  const role1=s.close?[175,165,177]:[119,128,137],role2=[137,127,117],role3=[127,124,132];
  const count=s.screens;
  let posts=0;
  async function layout(){
    const bad=await page.evaluate(()=>{
      const clipped=[...document.querySelectorAll('button,.file,#focus,#frameLabel,#progress,#summary,#readings,#message,#heading,#hint,#kicker')]
        .filter(e=>e.clientWidth>0&&e.scrollWidth>e.clientWidth+1).map(e=>e.id||e.className);
      if(document.documentElement.scrollWidth>innerWidth+1)clipped.push('page');
      const message=document.getElementById('message').getBoundingClientRect();
      if(message.height&&(message.top<0||message.bottom>innerHeight))clipped.push('retry explanation');
      const step=document.getElementById('stage').dataset.step;
      if(step==='retry'||step==='pick'){
        const primary=document.getElementById(step==='retry'?'capture':'send').getBoundingClientRect();
        if(primary.top<0||primary.bottom>innerHeight)clipped.push('primary action');
      }
      return clipped;
    });
    assert.deepEqual(bad,[],'overflow in single-screen controls');
  }
  async function verifyReadings(){
    const ids=(await readings.textContent()).match(/№\d+/g);
    assert.ok(await summary.isVisible());
    assert.deepEqual((await summary.innerText()).match(/№\d+/g),ids);
    assert.ok(!(await readings.isVisible()),'RGB hidden until expanded');
    await summary.tap();
    assert.ok(await readings.isVisible());
    assert.ok((await readings.innerText()).includes('RGB'));
    await summary.tap();
    assert.ok(!(await readings.isVisible()));
  }
  async function next(number,one=false){
    await page.waitForSelector('#stage[data-step=start] #focus:visible');
    assert.ok(await page.locator('#capture').isVisible());
    assert.ok(!(await send.isVisible()));
    for(const id of ['#heading','#frameLabel','#captureLabel'])
      assert.ok((await page.locator(id).textContent()).includes('№'+number),'missing screen '+number+' in '+id);
    const progress=(await page.locator('#progress').innerText()).match(/\d+/g).map(Number);
    assert.deepEqual(progress,one?[1,1]:posts?[number===1?1:2,2]:[number,count]);
    if(!posts)assert.deepEqual((await page.locator('#kicker').innerText()).match(/\d+/g).map(Number),[count,count]);
    assert.equal(traffic.length,posts);
    await layout();
  }
  async function shoot(reference,gray,step,close){
    const tile={...(reference?ref:adj),x:960,y:720,w:1170,h:1160,angle:reference?-2:3,gray};
    if(close)Object.assign(tile,{x:1168,y:701,w:1200,h:1195,angle:-1,px:-.02,py:.015,glare:close.glare});
    if(s.readyPair)Object.assign(tile,{x:reference?913:1082,y:posts?738:707,angle:reference?-2:2,px:reference ? .043 : -.037});
    const image=await page.evaluate(render,{tiles:[tile],turn:reference&&!s.readyPair?0:90,close,jpeg:close ? .93 : 0,
      camera:s.readyPair?{noise:3,blur:.85,gradient:.05}:undefined});
    const previous=await readings.textContent();
    const buffer=Buffer.from(image.bytes,'base64');
    if(s.readyPair)assert.equal(buffer.readUInt16BE(),0xffd8,'JPEG camera image');
    await page.locator(reference||s.readyPair?'#capture':'#gallery').setInputFiles({
      name:close?'display.jpg':'display.png',mimeType:close?'image/jpeg':'image/png',buffer
    });
    await page.waitForFunction(old=>{
      const step=document.getElementById('stage').dataset.step;
      return ['pick','retry'].includes(step)||(step==='start'&&document.getElementById('readings').textContent!==old);
    },previous);
    const actual=await page.locator('#stage').getAttribute('data-step');
    assert.equal(actual,step,'shot '+gray+' '+await page.locator('#message').textContent());
    assert.equal(traffic.length,posts,'never send measurements on camera return');
    assert.equal(await send.isVisible(),step==='pick');
    if(step==='retry'){
      assert.ok(await page.locator('#message').isVisible());
      assert.ok(await page.locator('#capture').isVisible());
      assert.equal(await readings.textContent(),previous,'retry must keep previous readings');
      if(close)assert.match(await page.locator('#message').innerText(),/glare|shadow|блик|тени/i);
    }else{
      await verifyReadings();
      const row=(await readings.textContent()).split('\n').at(reference?0:-1);
      const rgb=row.split('RGB').at(-1).trim().split(' · ').map(Number);
      assert.ok(rgb.length===3&&rgb.every((v,k)=>Math.abs(v-gray[k])<=(close?4:0)),
        'incorrect reading '+rgb+' expected '+gray);
      await layout();
      return rgb;
    }
    await layout();
  }
  async function submit(rgb,round=posts+1){
    const ids=(await readings.textContent()).match(/№\d+/g);
    assert.deepEqual(ids,posts?['№1','№'+count]:count===3?['№1','№2','№3']:['№1','№2']);
    assert.ok(!await page.locator('#capture').isVisible());
    assert.ok(await send.isEnabled());
    const retaking=s.redo&&posts===1;
    await send.tap();
    await page.waitForSelector(retaking?'#stage[data-step=start] #focus:visible':'#stage[data-step=done]');
    assert.equal(traffic.length,++posts);
    const sent=traffic[posts-1];
    assert.equal(sent.headers['x-lumapair'],token);
    assert.equal(sent.headers['x-lumapair-round'],String(round));
    assert.equal(sent.headers['content-type'],'text/plain');
    assert.equal(sent.body,rgb.join(','),'RGB order and count for the requested screens');
    if(retaking){
      assert.match(await page.locator('#count').innerText(),/37/);
      assert.match(await page.locator('#journey').innerText(),/3 \/ 4/);
      return;
    }
    await page.waitForFunction(sentCount=>{
      const action=sentCount===1?/try\s+for\s+90\s+seconds|попробовать\s+на\s+90\s+секунд/i:
        /keep\s+changes|сохранить\s+изменения/i;
      return action.test(document.getElementById('hint').innerText);
    },posts);
    assert.ok(!await page.locator('#capture').isVisible());
    assert.ok(!await summary.isVisible());
    assert.ok(!await send.isVisible());
    assert.equal(await page.locator('#count').isVisible(),posts>=2);
    await layout();
  }
  if(s.readyPair){
    // The PC is ready for photos before issuing the QR code.
    // No hardware state reaches the phone. Its first stage is already base.
    assert.equal(await page.locator('html').getAttribute('lang'),'ru');
    for(const trial of [false,true]){
      if(trial){
        advance('preview 2 90 seq 2 2 1');
        await page.waitForSelector('#count:visible');
        assert.match(await page.locator('#count').innerText(),/90/);
      }
      await next(1);
      assert.match(await page.locator('#journey').innerText(),trial?/Шаг 3 \/ 4/:/Шаг 1 \/ 4/);
      assert.match(await page.locator('#heading').innerText(),/Ноутбук №1/);
      assert.equal(await readings.textContent(),'');
      // Portrait photos from the same position with a slight hand movement,
      // sensor noise, screen flicker and moire. The second pair is closer.
      const first=await shoot(true,trial?[164,155,169]:[165,156,169],'start',{slope:.6,pwm:9,moire:5});
      await next(2);
      const second=await shoot(false,trial?[146,151,151]:[146,163,153],'pick',{slope:.7,pwm:12,moire:7});
      assert.equal(await send.innerText(),trial?'Проверить новые цвета':'Сравнить на компьютере');
      await submit([...first,...second]);
      assert.match(await page.locator('#journey').innerText(),trial?/Шаг 4 \/ 4/:/Шаг 2 \/ 4/);
      assert.match(await page.locator('#hint').innerText(),trial?/Сохранить изменения/:/Попробовать на 90 секунд/);
    }
    advance('saved 2 0 seq 2 2 1');
    await page.waitForSelector('#stage[data-tone=good][data-step=done]');
    assert.match(await page.locator('#heading').innerText(),/сохранены на ПК/i);
    for(const id of ['#count','#journey','#files','#details','#send'])
      assert.ok(!await page.locator(id).isVisible(),id+' hidden after saving');
    assert.equal(traffic.length,2);
    await layout();
    return '4 JPEGs, 2 confirmed measurements, saved';
  }
  if(s.mode){
    // Both prompts are read-only. The desktop alone changes the mode and
    // starts a new numbered round in the existing session.
    for(const locked of [false,true]){
      if(locked){
        advance('locked 2 0 seq 3 2 1');
        await page.evaluate(()=>window.dispatchEvent(new Event('online')));
        await page.waitForFunction(()=>document.getElementById('hint').innerText.includes('color settings'));
      }
      for(const lang of ['ru','en']){
        await page.locator('#'+lang).tap();
        const hint=await page.locator('#hint').innerText();
        assert.match(hint,lang==='ru'?/на компьютере/:/on the PC/);
        assert.doesNotMatch(hint,/режим|custom color|check mode/i);
        assert.match(await page.locator('#kicker').innerText(),/№2/);
        assert.ok(await page.locator('#linkTime').isVisible());
        assert.equal(await page.locator('#stage button:visible,#stage input:visible,#journey:visible,#count:visible,#details:visible').count(),0);
        assert.equal(traffic.length,0);
        await layout();
      }
    }
    advance('base 2 0 seq 3 2 1');
    await page.evaluate(()=>window.dispatchEvent(new Event('online')));
  }
  await next(1);
  if(s.wrong)await shoot(false,role2,'retry');
  if(s.retake){
    await shoot(true,[116,124,138],'start');
    await next(2);
    await page.locator('#undo').tap();
    await next(1);
  }
  await shoot(true,role1,'start');
  await next(2);
  if(s.close){
    // The first reading must survive a failed second shot, with no POST.
    const gray=[155,157,146];
    if(s.reject)await shoot(false,gray,'retry',s.close);
    const measured=await shoot(false,gray,'pick',s.reject?{slope:1}:s.close);
    await submit([...role1,...measured]);
    return 'adjusted RGB '+measured;
  }
  if(s.wrong)await shoot(true,[121,124,128],'retry');
  if(s.retake){
    await shoot(false,[134,126,119],'pick');
    await page.locator('#reset').tap();
    await next(2);
  }
  await shoot(false,role2,count===3?'start':'pick');
  if(count===3){
    await next(3);
    await shoot(false,role2,'retry'); // Duplicate image of the second monitor.
    await shoot(false,role3,'pick');
  }
  await submit([...role1,...role2,...(count===3?role3:[])],s.mode?2:1);
  if(count===3&&!s.mode){
    advance('preview 2 90 seq 3 3 1');
    await page.waitForSelector('#count:visible');
    assert.match(await page.locator('#count').innerText(),/90|1:30/);
    await next(1);
    const fresh=[120,128,136],adjusted=[124,127,134];
    await shoot(true,fresh,'start');
    await next(3);
    await shoot(false,adjusted,'pick');
    await submit([...fresh,...adjusted]);
    if(s.redo){
      const again=s.redo==='retryref',number=again?1:3;
      await next(number,true);
      await verifyReadings();
      assert.deepEqual((await readings.textContent()).match(/№\d+/g),[again?'№3':'№1']);
      assert.match(await page.locator('#hint').innerText(),/проба ещё идёт|preview is still running/i);
      const replacement=[126,129,132];
      if(s.rejoin){
        await page.goto('about:blank');
        await page.goto(base+'#'+token);
        await next(1);
        assert.equal(await readings.textContent(),'');
        await shoot(true,replacement,'start');
        await next(3);
        const newTarget=[127,130,132];
        await shoot(false,newTarget,'pick');
        await submit([...replacement,...newTarget]);
      }else{
        await shoot(again,again?fresh:adjusted,'retry');
        await shoot(again,replacement,'pick');
        assert.match(await page.locator('#reset').innerText(),new RegExp('№'+number));
        await submit(again?[...replacement,...adjusted]:[...fresh,...replacement]);
      }
      advance('saved 3 0 seq 3 3 1');
      await page.waitForSelector('#stage[data-tone=good][data-step=done]');
      assert.equal(traffic.length,3);
      assert.deepEqual(traffic.map(t=>t.headers['x-lumapair-round']),['1','2','3']);
      return s.rejoin?'new phone, fresh pair':s.redo+' keeps the other screen';
    }
  }
  if(s.outcomes){
    // Only the PC starts another comparison. Trigger the normal online
    // handler to fetch its next status without waiting through every poll.
    let round=1;
    async function update(phase,seconds=0){
      const previous=await page.locator('#heading').innerText();
      advance(phase+' '+round+' '+seconds+' seq 2 2 1');
      await page.evaluate(()=>window.dispatchEvent(new Event('online')));
      if(phase==='preview')await page.waitForSelector('#stage[data-step=start] #count:visible');
      else if(phase==='base')await page.waitForSelector('#stage[data-step=start] #focus:visible');
      else await page.waitForFunction(old=>document.getElementById('heading').innerText!==old,previous);
    }
    for(const result of ['timeout','missed','unchanged','reverted','notapplied','savefailed',
      'verifyfailed','retake','check','matched','limited','saved']){
      if(!['matched','limited','check','notapplied'].includes(result)){
        ++round;
        await update('preview',88);
        if(['missed','savefailed','verifyfailed','saved'].includes(result))await update('confirm',16);
      }
      await update(result);
      assert.equal(await page.locator('#stage').getAttribute('data-step'),'done');
      const good=['saved','matched'].includes(result);
      const tone=await page.locator('#stage').getAttribute('data-tone');
      assert.ok(['good','neutral','warn'].includes(tone));
      assert.equal(tone==='good',good,result);
      assert.doesNotMatch(await page.locator('#kicker').innerText(),/values sent|значения отправлены/i);
      if(!good)assert.ok(await page.locator('#kicker').evaluate(el=>{
        const probe=document.createElement('span');
        probe.style.color='var(--good)';
        el.append(probe);
        const distinct=getComputedStyle(el).color!==getComputedStyle(probe).color;
        probe.remove();
        return distinct;
      }),'green success label on '+result);
      for(const id of ['#count','#capture','#gallery','#summary','#send','#undo','#reset'])
        assert.ok(!await page.locator(id).isVisible(),result+' hides '+id);
      assert.ok(await page.locator('#hint').isVisible());
      assert.equal(traffic.length,1);
      await layout();
      ++round;
      await update('base');
      await next(1);
    }
  }
  return posts+' confirmed measurement(s)';
}
async function exercise(browser,s,i){
  const viewport=(s.mode||s.renew||i%3===0)?{width:320,height:568}:{width:390,height:844};
  const context=await browser.newContext({viewport,locale:s.locale||(i%2?'en-US':'ru-RU'),colorScheme:i%2?'dark':'light',isMobile:true,hasTouch:true,deviceScaleFactor:2,
    permissions:[],serviceWorkers:'block',acceptDownloads:false});
  const traffic=[],foreign=[],errors=[],stages=[];
  let phase=(s.mode?'unlock':s.renew?'review':'base')+' 1 0'+(s.screens?' seq '+s.screens+' 2 1':'');
  let sessionToken=token,ttl=s.screens&&!s.renew?'600':'53';
  try{
    await context.route('**/*',route=>{
      const r=route.request();
      if(r.url()===base&&r.method()==='GET')return route.fulfill({contentType:'text/html; charset=utf-8',body:html});
      if(r.url()===base+'stage'&&r.method()==='GET'&&r.headers()['x-lumapair']===sessionToken&&!r.postData()){
        if(s.readyPair&&stages.at(-1)!==phase)stages.push(phase);
        return route.fulfill({contentType:'text/plain',headers:{'X-LumaPair-Seconds':ttl},body:phase});
      }
      if(r.url()===base+'measure'&&r.method()==='POST'){
        traffic.push({headers:r.headers(),body:r.postData()});
        if(s.busyOnce&&traffic.length===1)return route.fulfill({status:503,body:'Service Unavailable'});
        const suffix=s.screens?phase.slice(phase.indexOf(' seq ')):'';
        if(s.redo&&traffic.length===2){
          phase=s.redo+' 3 37'+suffix;
          if(s.retryLost)return route.abort('connectionreset');
        }else phase=(phase.startsWith('base ')?'review '+phase.split(' ')[1]+' 0':
          'confirm '+phase.split(' ')[1]+' 24')+suffix;
        if(s.lostAck)return route.abort('connectionreset');
        return route.fulfill({status:200,contentType:'text/plain',body:''});
      }
      foreign.push(r.url());return route.abort();
    });
    const page=await context.newPage();page.setDefaultTimeout(4000);
    page.on('pageerror',e=>errors.push(e.message));
    page.on('console',msg=>{
      if(msg.type()!=='error')return;
      if((s.lostAck||s.retryLost)&&msg.text().includes('ERR_CONNECTION_RESET'))return;
      if(s.busyOnce&&msg.text().includes('503'))return;
      errors.push(msg.text());
    });
    await page.goto(base+'#'+token);
    assert.equal(page.url(),base);
    await page.waitForSelector(s.mode||s.renew?'#stage[data-step=done]':'#stage[data-step=start]');
    assert.equal(await page.locator('#linkTime').getAttribute('data-urgent'),String(ttl==='53'));
    if(s.renew){
      for(const lang of ['ru','en']){
        await page.locator('#'+lang).tap();
        const hint=await page.locator('#hint').innerText();
        assert.match(hint,lang==='ru'?/Новый QR-код/:/New QR code/);
        assert.doesNotMatch(hint,/Попробовать на 90|Try for 90/);
        assert.equal(await page.locator('#stage button:visible,#stage input:visible').count(),0);
        assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
      }
      // Scan the replacement QR. The PC still has the first measurements.
      await page.goto('about:blank');
      sessionToken='ab'.repeat(16);ttl='600';
      await page.goto(base+'#'+sessionToken);
      await page.waitForSelector('#stage[data-step=done]');
      assert.equal(page.url(),base);
      assert.match(await page.locator('#hint').innerText(),/Попробовать на 90 секунд/);
      assert.equal(await page.locator('#capture').isVisible(),false);
      phase='preview 2 90 seq 2 2 1';
      await page.waitForSelector('#stage[data-step=start] #count:visible');
      assert.match(await page.locator('#heading').innerText(),/Ноутбук №1/);
      assert.equal(traffic.length,0);
      assert.deepEqual(foreign,[]);assert.deepEqual(errors,[]);
      return 'new QR, same review, no duplicate POST';
    }
    if(s.screens){
      const detail=await exerciseSequence(page,s,traffic,next=>{phase=next;});
      if(s.readyPair)assert.deepEqual(stages,['base 1 0','review 1 0','preview 2 90','confirm 2 24','saved 2 0']
        .map(step=>step+' seq 2 2 1'));
      assert.deepEqual(foreign,[]);assert.deepEqual(errors,[]);
      return detail;
    }
    const fixture=await page.evaluate(render,s);
    const buffer=Buffer.from(fixture.bytes,'base64');
    const file={name:s.jpeg?'camera.jpg':'camera.png',mimeType:s.jpeg?'image/jpeg':'image/png',buffer};
    const start=Date.now();
    await page.locator(i%2?'#gallery':'#capture').setInputFiles(file);
    await page.waitForFunction(()=>!['start','reading','loading','detecting'].includes(document.getElementById('stage').dataset.step)
      || !document.getElementById('message').hidden);
    await page.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r))));
    const result=await page.evaluate(()=>{
      const el=id=>document.getElementById(id);
      const clipped=[...document.querySelectorAll('button,.file,.reading')].filter(e=>e.getBoundingClientRect().width>0&&e.scrollWidth>e.clientWidth+1);
      return {step:el('stage').dataset.step,message:el('message')?.textContent||el('hint')?.textContent,
        readings:[...document.querySelectorAll('.reading')].map(el=>el.textContent),
        clip:clipped.map(e=>e.id||e.className),overflow:document.documentElement.scrollWidth-document.documentElement.clientWidth};
    });
    const ms=Date.now()-start;
    const send=page.locator('#send'),ready=await send.isVisible()&&await send.isEnabled();
    assert.equal(traffic.length,0,'sent before confirmation');
    assert.deepEqual(foreign,[]);assert.deepEqual(errors,[]);
    assert.deepEqual(result.clip,[],'clipped controls '+result.clip);assert.ok(result.overflow<=1,'horizontal overflow');
    const detail=JSON.stringify(result);
    if(s.expected===valid)assert.ok(ready,'not ready '+detail);
    if(s.expected===invalid)assert.ok(!ready,'unexpectedly ready '+detail);
    if(!ready){
      assert.equal(result.step,'retry','bad photo must stay in retry '+detail);
      const retry=await page.evaluate(expected=>{
        const message=document.getElementById('message'),photo=document.getElementById('photo');
        const msg=message.getBoundingClientRect(),pic=photo.getBoundingClientRect();
        const shown=el=>{
          const rect=el.getBoundingClientRect(),style=getComputedStyle(el);
          return rect.width>0&&rect.height>0&&style.visibility!=='hidden'&&style.opacity!=='0';
        };
        const thumb=document.createElement('canvas');thumb.width=16;thumb.height=12;
        const target=thumb.getContext('2d');target.imageSmoothingQuality='high';
        target.drawImage(photo,0,0,16,12);
        const actual=target.getImageData(0,0,16,12).data;
        const difference=actual.reduce((sum,v,j)=>sum+Math.abs(v-expected[j]),0)/actual.length;
        return {reason:message.innerText.trim(),visible:shown(message),inView:msg.top>=-1&&msg.bottom<=innerHeight+1,
          above:msg.bottom<=pic.top+1,canvas:shown(photo)&&photo.width>=120&&photo.height>=120,
          difference,retry:[...document.querySelectorAll('#gallery,#capture,#reset')].some(el=>el.getBoundingClientRect().width>0&&!el.disabled)};
      },fixture.pixels);
      const info=JSON.stringify(retry);
      assert.ok(retry.visible&&retry.inView&&retry.above,'reason should be visible above the photo '+info);
      assert.ok(retry.reason.length>=12&&!/^(try again|please retake the photo|take another photo|повторите попытку|переснимите|сделайте новый снимок)[.! ]*$/i.test(retry.reason),'no specific reason '+info);
      assert.ok(retry.canvas&&retry.difference<=5,'original photo is missing or changed '+info);
      assert.ok(retry.retry,'no way to retake the photo '+info);
      if(/glare|clipped-center|dark-center|edgecase-dark-both|edgecase-white-both/.test(s.name))
        assert.match(retry.reason,/glare|light|shadow|bright|dark|exposure|flash|блик|т[её]мн|ярк|экспоз|засвет|тени|вспыш|осве[тщ]/i,'wrong rejection reason '+info);
    }
    if(ready){
      await send.tap();
      if(s.busyOnce){
        await page.waitForFunction(()=>{
          const b=document.getElementById('send');
          return !b.disabled&&/again|ещё раз/i.test(b.textContent);
        });
        assert.equal(traffic.length,1,'only a tap can resend a measurement');
        await send.tap();
      }
      await page.waitForFunction(()=>document.getElementById('stage').dataset.step==='done');
      if(s.lostAck||s.busyOnce){
        await page.waitForFunction(()=>document.getElementById('hint').textContent.includes('90'));
        assert.equal(traffic.length,s.busyOnce?2:1);
        assert.equal(traffic[0].body,traffic.at(-1).body);
      }
      assert.equal(traffic.length,s.busyOnce?2:1);assert.equal(traffic[0].headers['x-lumapair'],token);
      assert.equal(traffic[0].headers['x-lumapair-round'],'1');
      assert.equal(traffic[0].headers['content-type'],'text/plain');
      const raw=traffic[0].body;
      assert.match(raw,/^\d{1,3}(,\d{1,3}){5}$/);
      const rgb=raw.split(',').map(Number);
      assert.ok(rgb.every(c=>c>=0&&c<=255));
      if(s.tiles.length===2){
        const expected=fixture.centers;
        assert.ok(rgb.every((c,j)=>Math.abs(c-expected[j])<=(s.tol||1)),'wrong color or order '+raw+' expected '+expected);
      }
      if(s.name==='different-rgb'){
        // Follow a whole comparison using a fake PC clock and a new image.
        // No browser action can start a preview or commit monitor settings.
        await page.waitForFunction(()=>document.getElementById('hint').textContent.includes('90'));
        assert.ok(!await page.locator('#capture').isVisible());
        phase='preview 2 41';
        await page.waitForSelector('#count:visible');
        await page.locator('#capture').setInputFiles(file);
        await page.waitForSelector('#stage[data-step=retry]');
        assert.equal(traffic.length,1);
        const second=await page.evaluate(render,shot('closer',{}, {gray:[120,128,136]}));
        await page.locator('#gallery').setInputFiles({...file,buffer:Buffer.from(second.bytes,'base64')});
        await send.tap();
        await page.waitForFunction(()=>document.getElementById('count').textContent.includes('24'));
        assert.equal(traffic.length,2);
        assert.equal(traffic[1].headers['x-lumapair-round'],'2');
        assert.equal(traffic[1].body,second.centers.join(','));
        phase='saved 2 0';
        await page.waitForSelector('#count',{state:'hidden'});
        assert.equal(await page.locator('#photo').getAttribute('width'),'1');
        assert.ok(/saved/i.test(await page.locator('#heading').innerText()));
        assert.ok(!await send.isVisible());
      }
      assert.deepEqual(foreign,[]);assert.deepEqual(errors,[]);
    }
    return (ready?'ready '+traffic[0].body:'no send '+result.message)+' ('+ms+'ms)';
  }finally{await context.close();}
}
(async()=>{
  const match=new RegExp(argv.find(s=>!s.startsWith('--'))||'.','i');
  const selected=cases.filter(s=>match.test(s.name));assert.ok(selected.length,'No matching cases');
  const browser=await chromium.launch({executablePath:process.env.CHROME_PATH||undefined,
    headless:true,args:['--disable-background-networking','--disable-sync','--disable-component-update','--disable-breakpad',
    '--disable-crash-reporter','--disable-gpu','--host-resolver-rules=MAP * ~NOTFOUND','--proxy-server=http://127.0.0.1:9','--proxy-bypass-list=<-loopback>']});
  let passed=0,failed=0,probes=0;

  try{
    for(const [i,s] of selected.entries()){
      try{
        const detail=await exercise(browser,s,cases.indexOf(s));
        if(s.expected===probe)probes++;else passed++;

        if(!argv.includes('--brief')||s.expected===probe)console.log(s.expected===probe?'PROBE':'PASS',s.name,detail);
      }catch(e){
        failed++;const detail=e.message.slice(0,750);

        console.error('FAIL',s.name,detail);
      }
    }
  }finally{await browser.close();}
  console.log({passed,failed,probes});
  if(failed)process.exitCode=1;
})().catch(err=>{console.error(err);process.exitCode=1});
