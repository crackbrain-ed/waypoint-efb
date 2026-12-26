/* One clock (T, seconds) decides everything on screen: draw(T) can be called with any second in any order. */
const LEN=93.64, D1=2.4, C1=24.46, P1=27.8, BL=30.25, D2=31.64, V0=32.337, C2=81.13, EN=85.58; // where each scene begins, on the beat of the music (108 a minute: one count from 0:00.02 to the end; Dispatch is beat 66, 0:36.69); V0: where wayPoint's recording starts to run
const VL=49.7;
const $=s=>document.querySelector(s);
const clamp=(x,a=0,b=1)=>Math.min(b,Math.max(a,x)), mix=(a,b,p)=>a+(b-a)*p, prog=(t,a,b)=>clamp((t-a)/(b-a)), soft=p=>p*p*(3-2*p), out3=p=>1-Math.pow(1-p,3);
const stage=$('#stage'), desk=$('#desk'), cur=$('#cur'), capEl=$('#cap'), subEl=$('#sub'), black=$('#black'), endc=$('#end'), wallEl=$('#wall'), simC=$('#sim'), video=$('#wpv'), swEl=$('#sw'), swN=$('#swn');

/* ---------- the sim: whole screenshots, one slow eased camera move over each, soft dissolves between them ---------- */
const ease=p=>p-Math.sin(2*Math.PI*p)/(2*Math.PI)*.62; // starts and stops softly, moves evenly in between
// where the camera stands: middle x, middle y, zoom, all in parts of the picture
const VIEW={stand:t=>{const p=ease(prog(t,-.6,D1+.7));return[mix(.485,.500,p),mix(.515,.505,p),mix(1.035,1.095,p)]},
 park:()=>[.49,.51,1.04],
 climb:t=>{const p=ease(prog(t,C1-.8,BL+.5));return[mix(.520,.500,p),mix(.500,.520,p),mix(1.05,1.21,p)]},
 gold:t=>{const p=ease(prog(t,C1-.8,BL+.5));return[mix(.525,.500,p),mix(.525,.535,p),mix(1.03,1.17,p)]},
 dusk:t=>{const p=ease(prog(t,C2-.8,EN+.7));return[mix(.560,.556,p),mix(.535,.548,p),mix(1.165,1.13,p)]}};
const layer=e=>{const P={};for(const n of['stand','climb','gold','dusk']){const i=P[n]=new Image;i.src='film/'+n+'.jpg';i.alt='';e.append(i)}
 return L=>{for(const n in P)vis(P[n],false);for(const[n,t,a=1,v=n]of L){if(a<=0)continue;const i=P[n],[x,y,z]=VIEW[v](t),k=(m,z)=>clamp(m,.5/z,1-.5/z);vis(i,true);i.style.opacity=a;i.style.transform=`translate(${((.5-k(x,z)*z)*100).toFixed(4)}%,${((.5-k(y,z)*z)*100).toFixed(4)}%) scale(${z.toFixed(5)})`}}};
const simPic=layer(simC),overPic=layer($('#overp')),overEl=$('#over');

/* ---------- the desktop's windows, one of each, always in the same places ---------- */
$('#mark').innerHTML=IC.wp;const task=Taskbar(), menu=StartMenu(), br=Browser(), rex=Rex(), nav=Charts(), vol=Volanta(), upd=UpdBox(), tir=TrackIR(), fsr=FsReal(), vp=VPilot(), dlg=ConnectDlg(), pg=Pegasus(), wp=WayPoint(video), ms=SimWin(), pg2=Pegasus();$('#over').append(pg2);pg2.style.cssText+=';left:1200px;top:441px;transform:scale(.75);transform-origin:0 0';
const W={ms,br,nav,vol,upd,tir,rex,fsr,vp,dlg,pg,wp,task,menu};for(const e of Object.values(W))desk.insertBefore(e,cur);
const AT={br:[420,96],nav:[1296,452],vol:[1580,520],upd:[1840,730],tir:[1756,40],rex:[1616,8],fsr:[2060,30],vp:[904,60],dlg:[1065,122],pg:[24,20],wp:[24,516],ms:[1296,652],menu:[960,656],task:[0,1392]};
for(const n in W)if(n!='task'){W[n].style.left=AT[n][0]+'px';W[n].style.top=AT[n][1]+'px'}
let shown;
// a window opens in 220 ms and closes in 170, as Windows 11 does it: a little scale, a quick fade
const show=(n,z,st,p=1,sc=.92)=>{if(p<=0)return;shown.add(n);const e=W[n];vis(e,true);e.style.zIndex=z;const q=out3(p);e.style.opacity=clamp(p*2);e.style.transform=p<1?`scale(${sc+(1-sc)*q})`:'';if(st&&e.set)e.set(st)};
const pop=(t,a,z)=>Math.min(prog(t,a,a+.22),z==null?1:1-prog(t,z,z+.17));
const flag=(e,c,on)=>{if(e['_'+c]!==!!on){e['_'+c]=!!on;cls(e,c,on)}};
const bar=(time,day,open,front)=>{shown.add('task');vis(task,true);task.style.zIndex=50;txt(task.k.t,time);txt(task.k.d,day);for(const k of['web','sim','nav','vol','tir','rex','fsr','vp','pg','wp']){flag(task.k[k],'run',open.includes(k));flag(task.k[k],'on',front==k)}};
const DAY1='18/06/2026',DAY2='25/06/2026';
const cam=(cx,cy,z)=>{const x=clamp(cx,960/z,2560-960/z),y=clamp(cy,540/z,1440-540/z);desk.style.transform=`translate(${960-x*z}px,${540-y*z}px) scale(${z})`};
// one continuous camera through a scene: a curve through [second, x, y, zoom] that never overshoots and never stops dead
const rail=K=>{const m=[1,2,3].map(c=>{const y=K.map(k=>c==3?Math.log(k[3]):k[c]),d=[],s=[];for(let i=0;i<K.length-1;i++)d.push((y[i+1]-y[i])/(K[i+1][0]-K[i][0]));s[0]=0;s[K.length-1]=0;for(let i=1;i<K.length-1;i++){const a=d[i-1],b=d[i],h0=K[i][0]-K[i-1][0],h1=K[i+1][0]-K[i][0];s[i]=a*b<=0?0:3*(h0+h1)/((2*h1+h0)/a+(h1+2*h0)/b)}return{y,s}});
 return t=>{let i=0;while(i<K.length-2&&t>K[i+1][0])i++;const h=K[i+1][0]-K[i][0],u=clamp((t-K[i][0])/h),r=m.map(({y,s})=>{const a=u*u*u,b=u*u;return(2*a-3*b+1)*y[i]+(a-2*b+u)*h*s[i]+(3*b-2*a)*y[i+1]+(a-b)*h*s[i+1]});cam(r[0],r[1],Math.exp(r[2]))}};
const simIn=e=>{if(simC.parentNode!==e)e.prepend(simC)};

/* ---------- the hand ---------- */
// path: [departs, arrives, x, y]. Speeds up fast, brakes slowly, runs a little past on long ways and comes back.
const minj=p=>p*p*p*(10+p*(-15+6*p));
function hand(t,x,y,path){for(let i=0;i<path.length;i++){const[a,b,X,Y]=path[i];if(t<a)break;const dx=X-x,dy=Y-y,d=Math.hypot(dx,dy);if(t>=b||d<1){x=X;y=Y;continue}
  const p=(t-a)/(b-a),far=d>260,ov=far?1+Math.min(.028,9/d):1,k=far?.80:1;let s;if(p<k)s=minj(Math.pow(p/k,.82))*ov;else s=mix(ov,1,soft((p-k)/(1-k)));
  const bend=Math.sin(Math.PI*clamp(p/k))*Math.min(34,d*.05)*(i%2?1:-1);return[x+dx*s-dy/d*bend,y+dy*s+dx/d*bend]}return[x,y]}
let curOn,hot=[];const cursor=(p,beam)=>{curOn=true;cur.style.transform=`translate(${p[0].toFixed(2)}px,${p[1].toFixed(2)}px) scale(1.2)`;flag(cur,'beam',beam)};
const type=(s,t,a,dur)=>{const w=typeTimes(s,a,dur);return s.slice(0,w.filter(x=>t>=x).length)};
const typeTimes=(s,a,dur)=>{const g=[.9,1.25,.8,1.1,.75,1.2,.95,1.05];let sum=0,c=0;for(let i=0;i<s.length;i++)sum+=g[(i*3)%8];return[...s].map((_,i)=>a+dur*(c+=g[(i*3)%8])/sum)};
// where things are, measured once with each page open
const R={};function measure(){const box=(n,e)=>{let x=0,y=0,q=e;while(q&&q!==desk){x+=q.offsetLeft;y+=q.offsetTop;q=q.offsetParent}R[n]=[x,y,e.offsetWidth,e.offsetHeight,e]};for(const n in W)vis(W[n],true);const k=br.k;
 br.set({page:'list',tabs:1});box('go',k.go);br.set({page:'form',tabs:1,open:1});box('ac',k.ac);box('opt',k.optl);br.set({page:'form',picked:1,netOpen:1});box('net',k.net);box('n1',k.n1);box('n0',k.n0);box('cr',k.cr);
 br.set({page:'book',tabs:3});box('sb',k.sb);box('send',k.send);box('t1',k.t1);br.set({page:'file',tabs:3});box('fpl',k.fpl);
 for(const x of['web','start','sim','nav','vol','tir','rex','fsr','vp'])box('b_'+x,task.k[x]);rex.set({});box('mod',rex.k.m);box('later',upd.k.ok);box('m_sim',menu.k.sim);box('c',vp.k.c);box('ok',dlg.k.ok);
 const s=[...ms.stand.querySelectorAll('[data-k=s3],[data-k=go]')].map(e=>{let y=e.offsetTop,x=e.offsetLeft,q=e.offsetParent;while(q&&q!==ms.stand){x+=q.offsetLeft;y+=q.offsetTop;q=q.offsetParent}return[1296+x*.64584,684+y*.64584,e.offsetWidth*.64584,e.offsetHeight*.64584]});R.gate=s[0];R.fly=s[1];
 const p=(n,fx=.5,fy=.5)=>[R[n][0]+R[n][2]*fx,R[n][1]+R[n][3]*fy];
 const b=(n,x=.5)=>p('b_'+n,x,.5);
 PATH1=[[2.75,3.58,...b('web',.55)],[4.4,5.12,...p('go',.45,.6)],[5.45,5.82,...p('ac',.32,.55)],[6.36,6.56,...p('opt',.2,.24)],[6.72,6.98,...p('net',.6,.5)],[7.1,7.29,...p('n1',.42,.55)],[7.45,7.78,...p('cr',.55,.5)],[8.42,8.8,...p('sb',.55,.5)],[9.0,9.3,1090,690],[9.8,10.08,...p('t1',.5,.5)],[10.2,10.42,...p('send',.45,.55)],[10.7,11.1,...p('fpl',.6,.5)],[11.56,11.88,...b('start')],[11.98,12.2,...p('m_sim',.5,.4)],[12.6,12.93,...b('nav')],[13.3,13.52,...b('vol')],[13.9,14.2,...p('later',.5,.5)],[14.42,14.76,...b('tir')],[15.05,15.2,...b('rex')],[15.5,15.76,...p('mod',.5,.5)],[15.94,16.24,...b('fsr')],[16.52,16.74,...b('vp')],[16.86,17.12,...p('c',.5,.55)],[17.92,18.2,...p('ok',.55,.5)],[18.45,18.84,1916,1240]];
 CL1=[[3.72,'b_web'],[5.3,'go'],[5.9,'ac'],[6.62,'opt'],[7.05,'net'],[7.35,'n1'],[8.15,'cr'],[8.9,'sb'],[10.15,'t1'],[10.5,'send'],[11.5,'fpl'],[11.95,'b_start'],[12.27,'m_sim'],[13,'b_nav'],[13.54,'b_vol'],[14.3,'later'],[14.9,'b_tir'],[15.22,'b_rex'],[15.84,'mod'],[16.32,'b_fsr'],[16.86,'b_vp'],[17.2,'c'],[18.9,'ms']];
 const w=(x,y)=>[24+x*1.29167,552+y*1.29167];
 PATH2=[[V0-.25,V0+.30,...w(444,292)],[V0+.72,V0+1.52,...w(551,519)],[V0+1.95,V0+2.34,...w(581,250)],[V0+2.75,V0+3.40,...w(651,404)],[V0+3.72,V0+4.2,...w(875,114)],[V0+4.8,V0+5.5,...w(848,418)],[V0+13.6,V0+14.38,...w(418,123)],[V0+14.75,V0+15.5,...w(848,418)],[V0+24.0,V0+24.8,...w(418,123)],[V0+25.15,V0+25.9,...w(848,418)],[V0+32.5,V0+33.3,...p('gate',.42,.55)],[V0+33.55,V0+33.95,...p('fly',.45,.5)],[V0+46.7,V0+47.7,1880,1010]];
 CL2=[.40,1.72,2.44,3.64,4.35,14.53,24.93].map(v=>[V0+v]).concat([[V0+33.45,'gate'],[V0+34.1,'fly']]);
 for(const n in W)vis(W[n],false)}
let PATH1,PATH2,CL1,CL2;
const over=(n,p)=>{const r=R[n];return p[0]>=r[0]&&p[0]<=r[0]+r[2]&&p[1]>=r[1]&&p[1]<=r[1]+r[3]};
const press=(t,p,names)=>{for(const n of names){const e=R[n][4];if(e){flag(e,'h',over(n,p));flag(e,'dn',CL1.some(([a,m])=>m==n&&t>=a&&t<a+.11))}}};

/* ---------- the stopwatch: seconds of the pilot's own hands, from the first click of the evening ---------- */
// the first evening: real speed until LA, then faster and faster on one smooth curve, braked softly to a stop at five minutes (LE)
const LA=5.9, LE=18.91, SW1=(()=>{const st=.02,n=Math.round((LE-3.72)/st),run=G=>{const L=[0];let y=0;for(let i=0;i<n;i++){const t=3.72+(i+.5)*st,p=prog(t,LA,LE),br=1-soft(prog(t,LE-1.1,LE));y+=st*Math.exp(G*(1-Math.pow(1-p,4.5))*soft(clamp(p*4)))*br;L.push(y)}return L};let a=0,b=9;for(let i=0;i<40;i++){const m=(a+b)/2;run(m)[n]<300?a=m:b=m}const L=run(b),k=300/L[n];return t=>{const x=clamp((t-3.72)/st,0,n),i=Math.min(n-1,Math.floor(x));return mix(L[i],L[i+1],x-i)*mix(1,k,x/n)}})();
// the next evening, in seconds of the recording: his clicks up to Dispatch (the aircraft list takes its twelve seconds to come), the Apps list opened and closed, the aircraft loaded at the stand; else it stands
const SW2=v=>v<.4?0:Math.min(v,1.75)-.4+soft(prog(v,1.75,2.44))*13.74+clamp(v,2.44,4.35)-2.44+prog(v,13.6,14.6)+prog(v,24.0,25.0)+soft(prog(v,32.5,34.95))*41;
const hm=x=>`20:${String(40+Math.floor((x+5)/60)).padStart(2,'0')}`, utc=h=>`18:${h.slice(3)}Z`; // the first evening's taskbar: 20:40:05 at the first click

/* ---------- the first Thursday: one desktop, one hand, no cut ---------- */
const CAM1=rail([[2.4,1280,720,.75],[3.7,1240,800,.86],[4.6,1200,560,1.02],[5.4,1200,500,1.32],[6.2,1080,480,1.62],[7.2,1090,540,1.62],[8.0,1210,520,1.50],[9.0,1300,500,1.36],[9.8,1200,560,1.36],[10.5,1300,520,1.30],[11.4,1120,740,1.22],[12.2,1180,860,.98],[13.0,1290,735,.77],[14.6,1300,730,.757],[16.3,1290,725,.757],[17.4,1255,410,1.12],[18.35,1244,400,1.21],[18.9,1420,560,1.08],[20.9,1916,1033,1.55],[C1,1916,1033,1.55]]);
// a big window is laid out and painted, unseen, a second before it opens, so that opening it costs nothing
const warm=(n,t,a,st,tr)=>{if(t>a-1.2&&t<=a){shown.add(n);const e=W[n];vis(e,true);e.style.zIndex=1;e.style.opacity=.004;e.style.transform=tr||'';if(st&&e.set)e.set(st)}};
const OP={br:3.91,ms:12.52,nav:13.08,vol:13.63,upd:13.91,tir:15.02,rex:15.30,fsr:16.41,vp:16.97,dlg:17.24}, // when each window opens, on a half beat
 OW={nav:14.906,vol:16.017,ms:17.128,rex:19.628,vp:20.739,pg:22.128,fsr:23.517}; // and on the second evening, seconds of the recording
function first(t){wall();const vh=hm(SW1(OP.vp));warm('br',t,OP.br,{page:'list',lp:1});for(const n of['nav','vol','tir','rex','fsr'])warm(n,t,OP[n],{});warm('ms',t,OP.ms,{});warm('vp',t,OP.vp,{st:0,z:vh});warm('dlg',t,OP.dlg,{});const p=hand(t,1560,760,PATH1);CAM1(t);cursor(p,over('ac',p)&&t>5.7&&t<6.36);
 const c=hm(SW1(t)),o=[['br','web'],['ms','sim'],['nav','nav'],['vol','vol'],['tir','tir'],['rex','rex'],['fsr','fsr'],['vp','vp']].filter(([n])=>t>OP[n]).map(x=>x[1]);bar(c,DAY1,o,t>18.92?'sim':o[o.length-1]||'');press(t,p,['b_web','b_start','b_nav','b_vol','b_tir','b_rex','b_fsr','b_vp']);
 if(t>OP.br){let s;if(t<5.42)s={page:'list',lp:prog(t,4.0,4.6),hov:t>4.95?1:-1};
  else if(t<8.5)s={page:'form',lp:prog(t,5.44,5.7),open:t>5.9,openP:prog(t,5.92,6.03),typed:type('D-AW',t,6.0,.36),optHov:over('opt',p)&&t>6.3,picked:t>6.67,restP:prog(t,6.68,6.98),netOpen:t>7.07&&t<7.48,netP:prog(t,7.07,7.17)*(1-prog(t,7.40,7.48)),netHov:over('n1',p)?1:over('n0',p)?0:-1,net:t>7.38?'VATSIM':'Offline',creating:t>8.24};
  else if(t<9.0)s={page:'book',lp:prog(t,8.52,8.74)};
  else if(t<10.23)s={page:'ofp',tabs:2,lp:prog(t,9.03,9.3),scroll:WH.reduce((y,a)=>y+(t>a?96*(1-Math.exp(-(t-a)/.085)):0),0)};
  else if(t<10.61)s={page:'book',tabs:2};else s={page:'file',tabs:3,lp:prog(t,10.64,10.88)};
  show('br',10,s,pop(t,OP.br));const f=s.page;press(t,p,f=='list'?['go']:f=='form'?['cr']:f=='book'?['sb','send']:f=='file'?['fpl','t1']:['t1'])}
 const mn=(a,z)=>{if(t>a&&t<z+.17){const e=menu;shown.add('menu');vis(e,true);e.style.zIndex=49;const q=out3(prog(t,a,a+.2)),x=prog(t,z,z+.17);e.style.opacity=clamp(prog(t,a,a+.12)-x);e.style.transform=`translateY(${(1-q)*70+x*x*60}px)`;flag(menu.k.sim,'h',over('m_sim',p))}};mn(11.99,12.34);
 if(t>OP.ms)show('ms',t>18.92?40:20,{load:prog(t,12.7,13.0),p:mix(4,45,Math.pow(prog(SW1(t),SW1(OP.ms),300),.8)),bar:prog(t,12.8,13.0)},pop(t,OP.ms));
 if(t>OP.nav)show('nav',21,{},pop(t,OP.nav));
 if(t>OP.vol)show('vol',22,{z:utc(c)},pop(t,OP.vol));
 if(t>OP.upd&&pop(t,OP.upd,14.36)>0){show('upd',23,{},pop(t,OP.upd,14.36));press(t,p,['later'])}
 if(t>OP.tir)show('tir',24,{t:Math.min(t,LE)*3},pop(t,OP.tir));
 if(t>OP.rex)show('rex',25,{q:prog(t,15.93,16.08),dn:t>=15.84&&t<15.95},pop(t,OP.rex));
 if(t>OP.fsr)show('fsr',26,{},pop(t,OP.fsr));
 if(t>OP.vp){show('vp',33,{st:0,z:vh},pop(t,OP.vp));press(t,p,['c'])}
 if(t>OP.dlg){show('dlg',34,{a:type('WPT214',t,17.38,.3),b:type('A320',t,17.74,.18),f:t>17.70?2:1},pop(t,OP.dlg));press(t,p,['ok'])}}
const WH=[9.12,9.22,9.32,9.48,9.58]; // notches of the wheel over the plan

/* ---------- the next Thursday: one desktop, one press, wayPoint's line first and then the program it speaks of ---------- */
const v2=(v,x,y,z)=>[V0+v,x,y,z];
const CAM2=rail([[D2,1280,720,.75],v2(.35,1000,800,1.0),v2(1.7,760,850,1.36),v2(3.3,800,810,1.46),v2(4.5,840,820,1.52),v2(6.2,712,934,1.38),v2(8.8,700,934,1.42),v2(11.0,700,936,1.43),v2(13.0,705,940,1.38),v2(14.2,900,900,1.18),v2(15.2,1440,800,.95),v2(17.6,1460,800,.94),v2(19.2,1470,640,.925),v2(24.0,1460,610,.93),v2(25.4,800,480,1.22),v2(28.0,742,441,1.285),v2(31.6,738,441,1.30),v2(32.4,900,560,1.25),v2(33.3,1700,980,1.22),v2(34.4,1700,980,1.24),v2(35.6,816,476,1.16),v2(39.6,810,474,1.175),v2(41.2,770,456,1.235),v2(44.2,738,442,1.30),v2(45.4,760,500,1.22),v2(47.8,1280,720,.76),v2(49.7,1280,720,.75)]);
function second(t){const v=t-V0;wall();CAM2(t);const p=hand(t,1500,1010,PATH2),h=v<2.9?'20:40':v<13.4?'20:41':v<18.9?'20:42':v<37.6?'20:51':'20:52';
 const o=[[-9,'tir'],[-9,'wp'],[OW.nav,'nav'],[OW.vol,'vol'],[OW.ms,'sim'],[OW.rex,'rex'],[OW.vp,'vp'],[OW.pg,'pg'],[OW.fsr,'fsr']],q=o.filter(([a])=>v>a).map(x=>x[1]);
 bar(h,DAY2,q,v<33.4||v>46.8?q[q.length-1]:'sim');
 show('tir',11,{on:v>19.3,t});show('wp',12);cursor(p);
 for(const n in OW)warm(n,v,OW[n],{});
 if(v>OW.nav)show('nav',18,{},pop(v,OW.nav));
 if(v>OW.vol)show('vol',19,{z:utc(h)},pop(v,OW.vol));
 if(v>OW.ms){const x=prog(v,18.7,18.9),a=prog(v,19.2,19.5),b=prog(v,34.25,34.75);show('ms',21,{load:prog(v,17.4,17.8)*(1-a),p:x<.5?mix(4,7,prog(v,17.6,18.8)):100,bar:prog(v,17.6,17.8)*Math.abs(x-.5)*2,park:v>19.1?1-b:0,hov:over('gate',p)?3:-1,sel:v>33.47?3:-1,dn:v>34.1&&v<34.24},pop(v,OW.ms));if(v>34.15){simIn(ms.in);vis(simC,true);simPic([['stand',0,1,'park']])}else vis(simC,false)}
 if(v>OW.rex)show('rex',20,{},pop(v,OW.rex));
 if(v>OW.vp)show('vp',22,{st:v>40.60?2:v>40.35?1:0,h:'20:52',z:'20:51'},pop(v,OW.vp));
 if(v>OW.fsr)show('fsr',23,{},pop(v,OW.fsr));
 if(v>OW.pg){const g=v<28.22?'notice':v<32.25?'none':v<40.72?'pilot':v<44.1?'booking':'flight',at={notice:0,none:28.22,pilot:32.25,booking:40.72,flight:44.1}[g];
  const dn=[28.06,31.70,40.54,43.92].some(a=>v>=a&&v<a+.16);show('pg',24,{page:g,q:prog(v,at,at+.18),nt:1-prog(v,28.2,28.36),dn,spin:soft(prog(v,31.74,32.3))},pop(v,OW.pg))}}

function wall(){wallEl.style.display='block'}
const CAME=rail([[C2,1280,720,.75],[C2+1.0,1290,725,.765],[EN,1478,800,.92]]);
const CAMP=rail([[P1-.9,1280,720,.75],[P1+.3,1330,700,.79],[P1+2.2,1700,600,1.02],[BL+.4,1760,585,1.10]]);
const track=t=>({page:'flight',climb:1,alt:(33400+Math.floor((t-C2+1)*1.8)*20).toLocaleString('en'),gs:447+Math.floor((t-C2+1)*.7)});
const S=[[0,D1,t=>{full();simPic([['stand',t]]);cam(1280,720,.75)}],[D1,C1,first],
// after take-off, and some minutes on: one picture melts into the next while the camera keeps going
[C1,BL,t=>{full();const x=soft(prog(t,P1-1.35,P1-.15));simPic([...(x<1?[['climb',t]]:[]),['gold',t,x]]);if(t<P1-.9)cam(1280,720,.75);else CAMP(t);if(t>P1){put('pg',1500,250);show('pg',20,{page:'booking'},pop(t,P1));cursor(hand(t,2120,900,[[P1+.5,P1+1.45,2250,652]]))}}],
[BL,D2,t=>{if(t>D2-.9)second(t);black.style.display='flex'}],[D2,C2,second],
[C2,EN,t=>{full();simPic([['dusk',t]]);cam(1280,720,.75);put('pg',1600,588);show('pg',20,track(t))}],
[EN,LEN,()=>{endc.style.display='flex';endc.style.opacity=1}]];
// the soft passages between scenes lie on top
function between(t){let L=[],w=0;if(t>=D1&&t<D1+.55)L=[['stand',t,1-soft(prog(t,D1,D1+.55))]];else if(t>C1-.6&&t<C1)L=[['climb',t,1]],w=soft(prog(t,C1-.6,C1));else if(t>C2-.7&&t<C2)L=[['dusk',t,1]],w=soft(prog(t,C2-.7,C2));
 vis(overEl,!!L.length);if(L.length){overPic(L);overEl.style.opacity=w||1;const p=t>C2-1&&t<C2;vis(pg2,p);if(p)pg2.set(track(t))}
 const b=t<BL?soft(prog(t,BL-.35,BL)):1-soft(prog(t,D2,D2+.45));black.style.opacity=t>D2-.9&&t<D2?.995:b;black.style.color=`rgba(233,236,239,${soft(prog(t,BL+.1,BL+.45))*(1-soft(prog(t,D2-.3,D2)))})`;if(b>0&&t>BL-.35&&t<D2+.45)black.style.display='flex';endc.style.setProperty('--o',soft(prog(t,EN+.05,EN+.6)));if(t>EN-.6&&t<EN){endc.style.display='flex';endc.style.opacity=soft(prog(t,EN-.6,EN))}}
function full(){simIn(desk);vis(simC,true)}
function put(n,x,y){W[n].style.left=x+'px';W[n].style.top=y+'px';W[n].moved=1}

/* ---------- words ---------- */
const CAP_=[[0,D1,'Thursday, 20:40. At the stand.'],[D1+.3,5.9,'Vienna to Hamburg, 1 h 35.'],[5.9,8.6,'Booking the flight at vAMSYS.'],[8.6,11.75,'Checking the SimBrief plan, filing it at VATSIM.'],[11.75,14.6,'Opening MSFS, Navigraph Charts and Volanta by hand.'],[14.6,16.7,'Then TrackIR, REX weather and FSRealistic.'],[16.7,18.8,'Typing callsign and aircraft type into vPilot.'],[19.3,C1-.3,'20:45. MSFS is still loading.'],[C1,P1-.9,'21:28. Take-off.'],[P1,BL,'21:34. Pegasus was never started. Nothing was tracked.'],[BL+.3,D2+3,'An example evening. Other programs\' windows are redrawn.'],
 [V0+5.6,V0+13.3,'20:41. Booked, planned and filed on the sites\' own pages.'],[V0+13.9,V0+18.9,'20:42. wayPoint opens the charts, Volanta, then MSFS.'],[V0+18.9,V0+24.8,'20:51. MSFS is ready. The other programs follow.'],[V0+32.4,V0+34.9,'You load the aircraft at the stand yourself.'],[V0+35.5,V0+45.4,'wayPoint counts down, then connects vPilot and starts the flight in Pegasus. You can stop it.'],[C2+.3,EN-.3,'21:46. In the air, and Pegasus is tracking.']];
// The spoken lines, as in voice/lines.json. The one on the end card is written there already.
const SAY=[[2.7,7.03,'It\'s twenty to nine, and Hamburg is an hour and a half away.'],[19.4,24.15,'I\'ve been clicking for five minutes and I still haven\'t seen the aircraft.'],[28.25,30.61,'I forgot Pegasus again.'],[32.7,36.64,'I pick the flight and the aircraft, then press Dispatch.'],[38.84,44.03,'It books and files on the same sites I used, with my own sign-in.'],[48.74,53.24,'It opens my programs one by one while the sim loads.'],[78.9,82.52,'Everything\'s running and I can start on the cockpit.']];

let T=0;const mmss=t=>`${Math.floor(t/60)}:${String(Math.floor(t%60)).padStart(2,'0')}`;const word=(el,L,t)=>{const y=L.find(l=>t>=l[0]&&t<l[1]);if(y)txt(el,y[2]);vis(el,!!y);if(y)el.style.opacity=Math.min(prog(t,y[0],y[0]+.16),1-prog(t,y[1]-.12,y[1]))};
function draw(t){T=t=clamp(t,0,LEN);const s=S.findLast(s=>t>=s[0])||S[0];shown=new Set;curOn=false;wallEl.style.display=black.style.display=endc.style.display='none';if(pg.moved){pg.moved=0;put('pg',...AT.pg);pg.moved=0}
 if(s[2]===first||s[2]===second)vis(simC,false);s[2](t);between(t);for(const n in W)if(!shown.has(n))vis(W[n],false);vis(cur,curOn);
 word(capEl,CAP_,t);word(subEl,SAY,t);{const a=t>=D1&&t<C1,b=t>=D2&&t<C2,x=a?SW1(t):b?SW2(t-V0):0;swEl.style.visibility=a||b?'':'hidden';swEl.style.opacity=a?Math.min(prog(t,D1,D1+.4),1-prog(t,C1-.5,C1)):Math.min(prog(t,D2,D2+.4),1-prog(t,C2-.5,C2));txt(swN,mmss(x+1e-6))}sync(t)}
/* wayPoint's recording runs on the same clock: started at its place, nudged back when it drifts */
let playing=false;function sync(t){const v=clamp(t-V0,0,VL),live=playing&&t>=V0&&t<V0+VL;if(live){const d=video.currentTime-v;if(video.paused)video.play().catch(()=>{});if(Math.abs(d)>.25&&!video.seeking)video.currentTime=v;else{const r=Math.abs(d)<.018?1:clamp(1-d*1.5,.85,1.18);if(Math.abs(video.playbackRate-r)>.004)video.playbackRate=r}}else{if(!video.paused)video.pause();const near=t>D2-6&&t<C2+1;if((near||!playing)&&Math.abs(video.currentTime-v)>.012&&!video.seeking)video.currentTime=v}}
window.settle=async()=>{for(let i=0;i<60;i++){sync(T);await new Promise(r=>setTimeout(r,16));if(!video.seeking&&Math.abs(video.currentTime-clamp(T-V0,0,VL))<.03)break}await new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))};

/* ---------- the clock ---------- */
const q=new URLSearchParams(location.search).get('t');
let t0=0,base=0;const btn=$('#play'),mute=$('#mute'),rng=$('#rng'),tm=$('#tm');rng.max=LEN;
const box=$('#frame'),face=(b,w,d)=>{const[p,s]=[b.querySelector('path'),b.querySelector('span')];if(s.textContent!==w){s.textContent=w;b.title=w}if(p.getAttribute('d')!==d)p.setAttribute('d',d)};
const PLAY='M8 5v14l11-7z',PAUSE='M6 5h4v14H6zM14 5h4v14h-4z',AGAIN='M12 5V1L7 6l5 5V7a6 6 0 1 1-6 6H4a8 8 0 1 0 8-8z',QUIET=mute.querySelector('path').getAttribute('d'),LOUD='M3 9v6h4l5 5V4L7 9zM14 8v8a4.500 4.500 0 0 0 0-8z';
const ui=()=>{playing?face(btn,'Pause',PAUSE):T>=LEN?face(btn,'Play again',AGAIN):face(btn,'Play',PLAY);box.classList.toggle('still',!playing);if(document.activeElement!==rng||!rng.matches(':active'))rng.value=T;tm.textContent=`${mmss(T)} / ${mmss(LEN)}`;rng.setAttribute('aria-valuetext',`${mmss(T)} of ${mmss(LEN)}`)};
let lastUi=0;function tick(now){if(!playing)return;const t=base+(now-t0)/1000;draw(Math.min(t,LEN));Sound.at(T);if(now-lastUi>200){lastUi=now;ui()}if(t>=LEN){playing=false;Sound.stop();ui();return}requestAnimationFrame(tick)}
const play=()=>{if(playing)return;if(T>=LEN)T=0;base=T;playing=true;Sound.from(T);ui();requestAnimationFrame(n=>{t0=n;tick(n)})};
const pause=()=>{playing=false;Sound.stop();draw(T);ui()};
const seek=t=>{draw(t);base=T;t0=performance.now();Sound.from(T);ui()};window.seek=seek;window.film={play,pause,seek,get t(){return T}};
/* It plays while it is seen. Who stops it by hand starts it by hand; where less movement is wanted it waits for its button. */
let byHand=matchMedia('(prefers-reduced-motion: reduce)').matches||q!==null,seen=false,isReady=false;
const look=()=>{if(!isReady)return;const on=seen&&!document.hidden;if(!on&&playing)pause();else if(on&&!playing&&!byHand&&T<LEN)play()};
document.addEventListener('visibilitychange',look);new IntersectionObserver(a=>{seen=a.at(-1).intersectionRatio>.3;look()},{threshold:[0,.3,.31]}).observe($('#frame'));
/* The controls come with the mouse, a touch or a key, and stay while it stands still. The first touch only brings them, also where a button comes up under the finger. */
let hide=0,woke=false;const wake=()=>{box.classList.add('bar');clearTimeout(hide);hide=setTimeout(()=>$('#ctl').matches(':hover')&&matchMedia('(hover:hover)').matches?wake():box.classList.remove('bar'),2600)};
box.onpointermove=wake;box.onpointercancel=()=>{woke=false};box.onpointerdown=e=>{woke=e.pointerType==='touch'&&!box.classList.contains('bar')&&!box.classList.contains('still');wake()};box.onpointerleave=e=>{if(e.pointerType==='mouse')box.classList.remove('bar')};addEventListener('keydown',wake);
box.addEventListener('click',e=>{if(woke&&!e.target.closest('.off')){e.stopPropagation();e.preventDefault()}woke=false},true);
$('#full').hidden=!document.fullscreenEnabled;$('#full').onclick=()=>{(document.fullscreenElement?document.exitFullscreen():document.documentElement.requestFullscreen?.())?.catch?.(()=>{})};
btn.onclick=()=>{if(!isReady)return;byHand=playing;playing?pause():play()};mute.onclick=()=>{if(!isReady)return;const on=Sound.toggle();face(mute,on?'Mute':'Unmute',on?LOUD:QUIET);mute.classList.toggle('off',!on);mute.querySelector('span').classList.toggle('sr',on);if(on)Sound.from(T);if(on&&!playing)Sound.stop()};rng.oninput=()=>{if(isReady)seek(+rng.value)};
rng.onkeydown=e=>{const by={ArrowRight:2,ArrowUp:2,ArrowLeft:-2,ArrowDown:-2}[e.key];if(by&&isReady){e.preventDefault();seek(clamp(T+by,0,LEN));rng.value=T}};
stage.onclick=()=>btn.click();addEventListener('keydown',e=>{if(e.target===rng||e.target.tagName==='BUTTON')return;if(e.key===' '){e.preventDefault();btn.click()}});
const fit=()=>stage.style.setProperty('--k',$('#frame').clientWidth/1920);new ResizeObserver(fit).observe($('#frame'));fit();
// It starts as soon as the fonts and pictures are there, and without them after three seconds. The recording is not waited for: it is first seen half a minute in.
window.ready=Promise.race([new Promise(r=>setTimeout(r,3000)),Promise.all([document.fonts.load('30px B612').catch(()=>{}),document.fonts.load('bold 30px B612').catch(()=>{}),...[...document.images].map(i=>i.decode().catch(()=>{}))])]).then(async()=>{measure();
 const by=performance.now()+1500;if(q===null)for(let t=.3;t<LEN&&performance.now()<by;t+=1.1){draw(t);await new Promise(r=>requestAnimationFrame(r))} // once through under the cover, so that little is drawn for the first time while playing; a slow screen does not hold up the start
 draw(+q||0);await settle();document.body.classList.add('ok');ui();isReady=true;wake();look();return true});
