/* Factories for every window in the film. Each returns an element whose changing parts carry data-k; `set` fills them. */
const ICON=p=>`<span class="ic"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round">${p}</svg></span>`;
const IC={
 folder:ICON('<path d="M3 6.5h6l2 2.500h10V19H3Z" fill="#e8b84a" stroke="#b98a22"/>'),
 web:ICON('<circle cx="12" cy="12" r="9" fill="#2a5f8f" stroke="#8ec3ec"/><path d="M3 12h18M12 3c3 3 3 15 0 18M12 3c-3 3-3 15 0 18" stroke="#8ec3ec"/>'),
 sky:ICON('<path d="M7 18h10a4 4 0 0 0 .5-8A6 6 0 0 0 6 9.500 4.300 4.300 0 0 0 7 18Z" fill="#46617c" stroke="#cfe2f4"/>'),
 sim:ICON('<rect x="2.500" y="2.500" width="19" height="19" rx="4" fill="#17324f" stroke="#4d7fae"/><path d="M12 5.500v13M5.500 12.500 12 10l6.500 2.500M9.500 18l2.500-1 2.500 1" stroke="#fff"/>'),
 vp:ICON('<rect x="2.500" y="2.500" width="19" height="19" rx="3" fill="#2c2c2c" stroke="#777"/><path d="M7 7.500 12 17l5-9.500" stroke="#4ecbd8" stroke-width="2"/>'),
 pg:ICON('<rect x="2.500" y="2.500" width="19" height="19" rx="4" fill="#1b2a52" stroke="#4d7df0"/><path d="M9 18V6.500h4a3.300 3.300 0 0 1 0 6.600H9" stroke="#fff" stroke-width="2"/>'),
 rex:ICON('<rect x="2.500" y="2.500" width="19" height="19" rx="3" fill="#0b0b0b" stroke="#555"/><path d="M8.500 15h7a3 3 0 0 0 .3-6 4.200 4.200 0 0 0-8-.6A3.300 3.300 0 0 0 8.500 15Z" fill="#fff" stroke="none"/><path d="m8.500 17-.8 2M12 17l-.8 2M15.500 17l-.8 2" stroke="#8f9499"/>'),
 nav:ICON('<rect x="2.500" y="2.500" width="19" height="19" rx="4" fill="#1b2a44" stroke="#46618e"/><path d="m5.500 17 5-6 3 3 5-7" stroke="#b06fd0" stroke-width="2.200"/><circle cx="5.500" cy="17" r="1.300" fill="#fff" stroke="none"/><circle cx="18.500" cy="7" r="1.300" fill="#fff" stroke="none"/>'),
 vol:ICON('<rect x="2.500" y="2.500" width="19" height="19" rx="4" fill="#101010" stroke="#5c4bd6"/><path d="M7 8l5 9 5-9" stroke="#fff" stroke-width="1.800"/>'),
 tir:ICON('<rect x="2.500" y="2.500" width="19" height="19" rx="3" fill="#3f4143" stroke="#77797b"/><circle cx="8" cy="14.500" r="1.700" fill="#f0a030" stroke="none"/><circle cx="16" cy="14.500" r="1.700" fill="#f0a030" stroke="none"/><circle cx="12" cy="8" r="1.700" fill="#f0a030" stroke="none"/>'),
 fsr:ICON('<rect x="2.500" y="2.500" width="19" height="19" rx="3" fill="#182434" stroke="#0a7fd0"/><path d="M5.500 12h2.500l1.500-5 3 10 2.200-7.500 1.300 2.500h2.500" stroke="#0a8fe6"/>'),
 wp:'<span class="ic"><svg viewBox="0 0 256 256"><path d="M128 8 128 98A30 30 0 0 0 98 128L8 128Z" fill="#84c3f7"/><path d="M128 8 248 128 158 128A30 30 0 0 0 128 98Z" fill="#3f95dd"/><path d="M8 128 98 128A30 30 0 0 0 128 158L128 248Z" fill="#1c76c5"/><path d="M248 128 128 248 128 158A30 30 0 0 0 158 128Z" fill="#0b5aa3"/></svg></span>',
 gear:ICON('<circle cx="12" cy="12" r="3.500"/><path d="M12 3v3M12 18v3M3 12h3M18 12h3M5.600 5.600l2.200 2.200M16.200 16.200l2.200 2.200M18.400 5.600l-2.200 2.200M7.800 16.200l-2.200 2.200"/>'),
 note:ICON('<path d="M6 3h9l4 4v14H6Z" fill="#e9eef4" stroke="#8a97a5"/><path d="M9 11h7M9 14.500h7M9 18h4" stroke="#6d7c8c"/>'),
 calc:ICON('<rect x="5" y="3" width="14" height="18" rx="2" fill="#3b4048"/><path d="M8 7h8M8 12h1M12 12h1M16 12h0M8 16h1M12 16h1M16 16h0"/>'),
 pic:ICON('<rect x="3" y="5" width="18" height="14" rx="2" fill="#2c4f70"/><path d="m4 17 5-5 4 4 3-3 4 4"/>'),
 net:ICON('<path d="M4 10a12 12 0 0 1 16 0M7 13.500a7.500 7.500 0 0 1 10 0"/><circle cx="12" cy="17.500" r="1" fill="currentColor"/>'),
 spk:ICON('<path d="M4 10v4h3l4 3.500v-11L7 10ZM15 9.500a4 4 0 0 1 0 5M17.500 7a7.500 7.500 0 0 1 0 10"/>')};
const CAP='<div class="cap"><i></i><i></i><i></i></div>';
const mk=(cls,html,w,h)=>{const e=document.createElement('div');e.className=cls;e.innerHTML=html;if(w){e.style.width=w+'px';e.style.height=h+'px'}
 e.k={};for(const x of e.querySelectorAll('[data-k]'))e.k[x.dataset.k]=x;return e};
const txt=(e,s)=>{if(e._t!==s){e._t=s;e.innerHTML=s}}, cls=(e,c,on)=>e.classList.toggle(c,!!on), vis=(e,on)=>{const v=on?'':'none';if(e._v!==v){e._v=v;e.style.display=v}};

/* ---------- desktop ---------- */
function Taskbar(){return mk('task',`<div class="mid"><div class="b" data-k="start"><div class="st"><u></u><u></u><u></u><u></u></div></div><div class="srch">Search</div>
 <div class="b">${IC.folder}</div><div class="b" data-k="web">${IC.web}</div><div class="b" data-k="sim">${IC.sim}</div>${['nav','vol','tir','rex','fsr'].map(k=>`<div class="b" data-k="${k}">${IC[k]}</div>`).join('')}<div class="b" data-k="vp">${IC.vp}</div><div class="b" data-k="pg">${IC.pg}</div><div class="b" data-k="wp">${IC.wp}</div></div>
 <div class="right"><span class="tray">${ICON('<path d="m7 14 5-5 5 5"/>')}</span><span>ENG<br>INTL</span><span class="tray">${IC.net}</span><span class="tray">${IC.spk}</span><div><span data-k="t">20:40</span><br><small data-k="d">18/06/2026</small></div></div>`)}
function StartMenu(){const a=[['web','Browser'],['folder','File Explorer'],['sim','Microsoft Flight Simulator 2024'],['nav','Navigraph Charts'],['vol','Volanta'],['rex','REX Atmos CORE'],['tir','TrackIR 5'],['fsr','FSRealistic'],['vp','vPilot'],['pg','Pegasus'],['gear','Settings'],['note','Notepad'],['calc','Calculator'],['pic','Photos']];
 return mk('menu',`<div class="s">Search for apps, settings and documents</div><h6 style="top:86px">Pinned</h6>${a.map(([i,n],k)=>`<div class="p" data-k="${i}" style="left:${34+(k%6)*96}px;top:${118+Math.floor(k/6)*92}px">${IC[i]}${n}</div>`).join('')}<h6 style="top:398px">Recommended</h6><div style="position:absolute;left:52px;top:434px;color:#9aa1aa">The more you use your device, the more we'll show your recent files here.</div><div class="foot"></div>`)}

/* ---------- browser ---------- */
const FL=[['18:55','WPT142','Frankfurt','EDDF','20:20','1:25','335'],['19:15','WPT214','Hamburg','EDDH','20:50','1:35','414'],['19:40','WPT318','Düsseldorf','EDDL','21:15','1:35','425'],['20:05','WPT406','Zurich','LSZH','21:25','1:20','326'],['20:20','WPT512','Amsterdam','EHAM','22:10','1:50','518'],['20:45','WPT227','Graz','LOWG','21:25','0:40','81'],['21:10','WPT642','Rome','LIRF','22:45','1:35','420'],['21:25','WPT718','Warsaw','EPWA','22:40','1:15','302'],['21:40','WPT330','Barcelona','LEBL','23:55','2:15','732'],['22:00','WPT155','Munich','EDDM','23:00','1:00','193'],['22:15','WPT804','Bucharest','LROP','23:55','1:40','466']];
const vaShell=(on,main)=>`<div class="va"><div class="side"><h5>Westport Virtual</h5><p>Dashboard</p><h6>Flight Centre</h6>${['Dispatch','Bookings','Jumpseat','PIREPs'].map(x=>`<p class="${x===on?'on':''}">${x}</p>`).join('')}<h6>Airline</h6><p>Fleet</p><p>Routes</p><p>Events</p><p>Pilots</p><p>Documents</p></div><div class="top"><span>Flights From LOWW</span><span data-k="utc"></span><u></u></div><div class="main">${main}</div></div>`;
const PAGES={
 list:()=>vaShell('Dispatch',`<div class="crumb">Flight Centre / Dispatch</div><div style="display:flex;align-items:center;gap:10px"><h1>From Vienna</h1><span class="btn" style="margin-left:auto">Jumpseat</span><span class="btn">Next hour</span></div>
  <div class="card" style="margin-top:18px;padding:4px 6px"><table><tr><th>Arrival</th><th>CS</th><th>Operator</th><th>Types</th><th>RMK</th><th>ETD</th><th>ETA</th><th>ETE</th><th>DST</th><th>Tags</th><th></th></tr>
  ${FL.map((f,i)=>`<tr data-k="r${i}"><td>${f[2]}<small>${f[3]}</small></td><td>${f[1]}</td><td>Westport Virtual</td><td><span class="tag">A320</span></td><td></td><td>${f[0]}</td><td>${f[4]}</td><td>${f[5]}</td><td>${f[6]} nm</td><td><span class="tag">Scheduled</span></td><td style="text-align:right"><span class="btn" style="padding:5px 12px" ${i==1?'data-k="go"':''}>Dispatch</span></td></tr>`).join('')}</table></div>`),
 form:()=>vaShell('Dispatch',`<div class="crumb">Flight Centre / Dispatch / WPT214</div><h1>Vienna → Hamburg</h1>
  <div style="display:grid;grid-template-columns:660px 380px;gap:22px;margin-top:20px"><div class="card" style="padding:20px 22px;position:relative"><label>Aircraft</label><div class="in s" data-k="ac" style="position:relative"><span data-k="acT"></span></div>
   <div data-k="opts" style="position:relative"><div class="drop" style="top:6px" data-k="optl"></div></div>
   <div data-k="rest"><div style="display:grid;grid-template-columns:1fr 1fr 1fr;gap:16px;margin-top:18px"><div><label>Callsign</label><div class="in">WPT214</div></div><div><label>Passengers</label><div class="in">156</div></div><div><label>Flight Level</label><div class="in">360</div></div></div>
   <div style="display:grid;grid-template-columns:1fr 1fr;gap:16px;margin-top:18px"><div><label>Your Departure Time</label><div style="display:grid;grid-template-columns:1fr 92px;gap:8px"><div class="in">18/06/2026</div><div class="in">19:15</div></div></div><div style="position:relative"><label>Network</label><div class="in s" data-k="net"><span data-k="netT"></span></div><div class="drop" data-k="netD" style="top:68px"><p data-k="n0">Offline</p><p data-k="n1">VATSIM</p><p>IVAO</p><p>PilotEdge</p></div></div></div>
   <div style="margin-top:22px;color:#7d8798;font-size:13px">WPT214 · LOWW → EDDH · 14,900 kg payload</div></div></div>
   <div data-k="sum" class="card" style="padding:20px 22px"><div style="font-size:15.5px;font-weight:650;color:#fff;margin-bottom:14px">Ready to dispatch</div><dl><dt>Aircraft</dt><dd>D-AWPT <i>change</i></dd><dt>Callsign</dt><dd>WPT214 · Flight WP214</dd><dt>Departure</dt><dd>18 Jun 19:15 UTC <i>adjust</i></dd><dt>Network</dt><dd><span data-k="sumN"></span> · Co-pilot Solo</dd></dl><div class="btn p" data-k="cr" style="margin-top:20px;display:block;text-align:center;padding:10px">Create Booking</div></div></div>`),
 book:()=>vaShell('Bookings',`<div class="crumb">BOOKING / WPT214</div><h1>Vienna → Hamburg</h1><div style="color:#a7b0c0;margin-top:6px" data-k="until"></div>
  <div style="display:grid;grid-template-columns:680px 340px;gap:22px;margin-top:18px"><div><div class="card" style="padding:20px 22px"><dl style="grid-template-columns:130px 1fr 130px 1fr"><dt>From</dt><dd>LOWW Vienna</dd><dt>To</dt><dd>EDDH Hamburg</dd><dt>Callsign</dt><dd>WPT214</dd><dt>Network</dt><dd>VATSIM</dd><dt>Aircraft</dt><dd>D-AWPT · A320</dd><dt>Flight Level</dt><dd>360</dd><dt>Departure</dt><dd>19:15 UTC</dd><dt>Arrival</dt><dd>20:50 UTC</dd><dt>Passengers</dt><dd>156</dd><dt>Alternate</dt><dd>EDDV Hannover</dd></dl></div>
  <div class="card" style="padding:16px 22px;margin-top:16px"><div class="lab">Operational Flight Plan</div><div style="font:13px/19px Consolas,monospace;color:#b4bccb;white-space:pre">LOWW/29 LANUX3C LANUX DCT VLM DCT HDO DCT RARUP RARUP4P EDDH/23
BLOCK FUEL  6900 KG     TRIP 3350     EST 01.15
ALTN EDDV   FL360       CI 20         TOW 64.1</div></div></div>
  <div class="card" style="padding:16px;display:grid;gap:9px;align-content:start;text-align:center"><span class="btn">Change Booking Details</span><span class="btn">Update SimBrief OFP</span><span class="btn" data-k="sb">SimBrief</span><span class="btn p" data-k="send">Send to VATSIM</span><span class="btn">Navigraph Charts</span><span class="btn">Make Additional Booking</span><span class="btn">Manual PIREP / File a Claim</span><span class="btn d">Cancel Booking</span><span class="btn d">Cancel &amp; Rebook</span></div></div>`),
 ofp:()=>`<div class="sb"><div class="top"><b>SimBrief</b><span>Dashboard</span><span>Dispatch</span><span>My Flights</span><span>Tools</span></div><div class="bar"><span>Edit Flight</span><span>Prefile</span><span>Export</span><span>PDF</span><span>Maps</span></div><div class="scroll"><div class="toc">OFP<br>ATC Flight Plan<br>Weather<br>NOTAM<br>Maps</div><pre data-k="ofp">[ OFP ]
--------------------------------------------------------------------
WPT214  18JUN2026    LOWW-EDDH   A320  D-AWPT  RELEASE 1840 18JUN26
OFP 1     VIENNA-HAMBURG
                      ALTN EDDV
ATC C/S   WPT214   18JUN2026   PAX  156
LOWW 29   STD 1915Z   ETD 1915Z   ETO 1928Z
EDDH 23   STA 2050Z   ETA 2043Z   EST 0115

MAXIMUM    TOW  78.0  LAW  66.0  ZFW  62.5  OPERATIONAL STOP
PLANNED    TOW  64.1  LAW  60.8  ZFW  57.4

COST INDEX 20       CRZ FL360      AVG W/C  M014     AVG ISA P04

ROUTE:
LOWW/29 LANUX3C LANUX DCT VLM DCT HDO DCT RARUP RARUP4P EDDH/23

--------------------------------------------------------------------
                         PLANNED FUEL
--------------------------------------------------------------------
FUEL                    ARPT        FUEL        TIME
--------------------------------------------------------------------
TRIP                     HAM        3350        0115
CONT  5 PCT                          168        0004
ALTN                     HAJ        1150        0026
FINRES                              1120        0030
--------------------------------------------------------------------
MINIMUM T/OFF FUEL                  5788        0215
--------------------------------------------------------------------
EXTRA                                912        0022
--------------------------------------------------------------------
T/OFF FUEL                          6700        0237
TAXI                     VIE         200        0013
--------------------------------------------------------------------
BLOCK FUEL               VIE        6900
PIC EXTRA                         .......
TOTAL FUEL                        .......
REASON FOR PIC EXTRA ...............

--------------------------------------------------------------------
IMPACT OF CHANGES
FL340  P0085KG  T M00.01      FL320  P0190KG  T M00.01
ZFW CHANGE 1000 KG            TRIP 0041 KG
--------------------------------------------------------------------</pre></div></div>`,
 file:()=>`<div class="mv"><div class="side"><b>myVATSIM</b><p>Dashboard</p><p>Pilots</p><p class="on">File Flight Plan</p><p>Bookings</p><p>Events</p><p>Statistics</p><p>Settings</p></div><div class="main"><h1>File Flight Plan</h1><div class="box">
 ${[['1fr 1fr 1fr 1fr',['Callsign','WPT214'],['Flight Rules','I - IFR'],['Type of Flight','S - Scheduled'],['Aircraft Type','A320']],['1fr 2fr 2fr',['Wake Category','M - Medium'],['Equipment','SDE2E3FGIJ1RWXY'],['Transponder','LB1']],['1fr 1fr 1fr 1fr',['Departure','LOWW'],['Off Blocks (UTC)','19:15'],['Altitude (ft)','36000'],['Cruising Speed (kt)','450']],['1fr 1fr 1fr 1fr',['Arrival','EDDH'],['Alternate','EDDV'],['Enroute Time','01:15'],['Fuel Endurance','02:37']]].map(([c,...f])=>`<div class="r" style="grid-template-columns:${c}">${f.map(([a,b])=>`<div class="f"><span>${a}</span><i>${b}</i></div>`).join('')}</div>`).join('')}
 <div class="r"><div class="f"><span>Route</span><i class="t">LANUX3C LANUX DCT VLM DCT HDO DCT RARUP RARUP4P</i></div></div>
 <div class="r" style="grid-template-columns:1.4fr 1fr 1fr 1fr">${[['PBN/','A1B1C1D1L1O1S2'],['DOF/','<span data-k="dof" style="all:unset"></span>'],['REG/','DAWPT'],['OPR/','WPT']].map(([a,b])=>`<div class="f"><span>${a}</span><i>${b}</i></div>`).join('')}</div>
 <div class="r" style="grid-template-columns:1fr 1.6fr;margin-bottom:18px"><div class="f"><span>EET/</span><i>LKAA0014 EDUU0041</i></div><div class="f"><span>RMK/</span><i>TCAS WESTPORT VIRTUAL</i></div></div>
 <span class="btn g">Clear</span><span class="btn" data-k="fpl">File Plan (FPL)</span></div></div></div>`};
const prog2=(p,a,b)=>Math.min(1,Math.max(0,(p-a)/(b-a)));
const fade=(e,p,dy)=>{vis(e,p>0);if(e._p!==p){e._p=p;e.style.opacity=p;e.style.transform=p<1?`translateY(${dy*(1-p)}px)`:''}};
const parts=(sec,p)=>{if(sec._l===p)return;sec._l=p;sec._i??=[...sec.querySelectorAll('.side,.top,.sb>.bar,.toc,pre,.main>.crumb,.main>h1,.main>div>*,.main>.card,.box>.r')].filter(x=>!x.parentNode.closest('.card'));const n=sec._i.length;sec._i.forEach((x,i)=>{const q=prog2(p,.62*i/n,.62*i/n+.3);if(x._q!==q){x._q=q;x.style.opacity=q==1?'':q}})};
function Browser(tabs){const P=Object.keys(PAGES).filter(p=>!tabs||tabs.includes(p));
 const e=mk('win br',`<div class="tabs"><div class="tab" data-k="t1"><b style="background:#3b5fd9"></b><span data-k="t1T">Westport Virtual - vAMSYS</span><em>×</em></div><div class="tab" data-k="t2"><b style="background:#1d2833"></b>SimBrief<em>×</em></div><div class="tab" data-k="t3"><b style="background:#4aa3df"></b>myVATSIM<em>×</em></div><div class="plus">+</div>${CAP}</div><div class="bar"><span>←</span><span style="color:#6b6f75">→</span><span data-k="re" style="width:14px">⟳</span><div class="url" data-k="url"></div><span>⋮</span></div><div class="page">${P.map(p=>`<section data-k="p_${p}" style="position:absolute;inset:0">${PAGES[p]()}</section>`).join('')}</div>`,1500,980);
 for(const x of e.querySelectorAll('.va,.sb,.mv'))x.style.cssText='position:absolute;inset:0';
 e.set=o=>{const p=o.page||'list',k=e.k;for(const q of P)vis(k['p_'+q],q===p);const t=p==='ofp'?2:p==='file'?3:1;vis(k.t2,(o.tabs||1)>1);vis(k.t3,(o.tabs||1)>2);cls(k.t1,'on',t==1);cls(k.t2,'on',t==2);cls(k.t3,'on',t==3);
  if(k.p_ac0){}txt(k.re,(o.lp??1)<1?'×':'⟳');parts(k['p_'+p],o.lp??1);txt(k.url,t==1?'vamsys.io':t==2?'dispatch.simbrief.com':'my.vatsim.net');
  if(k.r0)for(let i=0;i<FL.length;i++)cls(k['r'+i],'hov',o.hov===i);if(k.go)k.go.style.background=o.go?'#3b5fd9':'';
  if(k.ac){const r=o.picked?(o.restP??1):0;fade(k.rest,r,8);fade(k.sum,prog2(r,.25,1),8);fade(k.opts,!o.picked&&o.open?(o.openP??1):0,-6);cls(k.ac,'f',!o.picked&&o.open);txt(k.acT,o.picked?'D-AWPT | A320':(o.typed?`${o.typed}`:'<span class="ph">Search aircraft or registration…</span>')+(o.open?'<span class="caret"></span>':''));
   const all=['D-AWPT','D-AWPR','D-AWPK','D-AWPB','D-AWPS'].filter(r=>r.startsWith(o.typed||''));txt(k.optl,all.map((r,i)=>`<p class="${o.optHov&&i==0?'h':''}">${r} <span>| A320</span></p>`).join(''));
   txt(k.netT,o.net||'Offline');txt(k.sumN,o.net||'Offline');fade(k.netD,o.netOpen?(o.netP??1):0,-6);cls(k.net,'f',o.netOpen);cls(k.n1,'h',o.netHov==1);cls(k.n0,'h',o.netHov==0);cls(k.cr,'dn',o.cr);txt(k.cr,o.creating?'Creating booking…':'Create Booking')}
  if(k.send)cls(k.send,'dn',o.send);if(k.until)txt(k.until,`Please start your flight before ${o.wk?'26':'19'} Jun 2026 19:15 UTC`);
  if(k.ofp)k.ofp.style.transform=`translateY(${-(o.scroll||0)}px)`;if(k.fpl)cls(k.fpl,'dn',o.fpl);if(k.dof)txt(k.dof,o.wk?'260625':'260618')};
 return e}

/* ---------- REX Atmos CORE: the page on which the weather mode is picked, and the one after it ---------- */
function Rex(){const card=(t,p,q,b,k)=>`<div class="cd"><h3>${t}</h3><p>${p}</p><small>${q}</small><span class="bt" ${k?`data-k="${k}"`:''}>${b}</span></div>`;
 const sl=(t,v,p)=>`<div class="sl"><b>${t}</b><em>${v}</em><u><i style="left:${p}%"></i></u><span>Reset</span></div>`;
 const wx='<svg viewBox="0 0 48 40"><circle cx="16" cy="14" r="9" fill="none" stroke="#777" stroke-width="5" stroke-dasharray="4 3"/><path d="M16 30h22a8 8 0 0 0 1-16 11 11 0 0 0-21-1.500A9 9 0 0 0 16 30Z" fill="#fff"/><path d="m18 33-2 5M26 33l-2 5M34 33l-2 5" stroke="#888" stroke-width="3"/></svg>';
 const e=mk('win rex',`<div class="tb"><span style="width:15px;height:15px">${IC.rex}</span>REX Atmos CORE${CAP}</div><div class="nv"><span>Home</span><b>Weather</b><span>Atmos</span><span>Enviro</span><span>Presets</span></div>
 <section data-k="A"><div class="h">${wx}<div><b>Weather Mode Selection</b><small>Please select which weather mode you intend to use in the flight simulator.</small></div></div><div class="cs">${card('Live Weather','For use with the live weather of the simulator.','Lets you modify a selection of weather elements.','MODIFY NOW','m')}${card('METAR Weather','Real-world weather, by an ICAO code or a METAR report.','Lets you modify all weather elements.','MODIFY NOW')}${card('Custom Weather','Saved or imported weather presets, or your own scenario.','No real-time weather in this mode.','BUILD NOW')}</div></section>
 <section data-k="B"><div class="h">${wx}<div><b style="margin-top:7px">Live Weather</b></div></div><div class="ls"><div class="cd"><h4>Live Weather Depiction &amp; Visual Tuning</h4>${sl('Weather Impact Scale',100,34)}${sl('Mode',1,50)}<h4 style="margin-top:20px">Special Weather Elements</h4>${sl('Fog',0,2)}${sl('Cirrus Altitude',10000,62)}</div><div class="cd"><h4>Cloud Elements</h4>${sl('Visual Cloud Enhancement',0,2)}${sl('Cloud Luminance',0,50)}${sl('Buoyancy Factor',0,50)}${sl('Buoyancy Minimum Speed',0,50)}</div></div><span class="bt" style="right:18px;left:auto;bottom:14px;width:120px">Save</span></section>`,900,500);
 e.set=o=>{const q=o.q??0;fade(e.k.A,1-q,0);fade(e.k.B,q,0);cls(e.k.m,'dn',o.dn)};return e}

/* ---------- Navigraph Charts: the flight, and its route on the enroute chart ---------- */
// where the places of the flight are on both maps: x, y of 0..1
const WAY=[['LOWW',.80,.90],['LANUX',.735,.775],['VLM',.655,.625],['HDO',.565,.435],['RARUP',.315,.165],['EDDH',.19,.085]];
function mapDots(n,seed,f){let s='',a=seed;const R=()=>(a=(a*16807)%2147483647)/2147483647;for(let i=0;i<n;i++)s+=f(R(),R(),R());return s}
function Charts(){const W=742,H=484,pt=([,x,y])=>[x*W,y*H];const P=WAY.map(pt);
 const land=`<rect width="${W}" height="${H}" fill="#cfd9b8"/><path d="M0 0H330L318 30 268 26 236 52 190 34 150 66 120 40 70 74 0 60Z" fill="#cfe4ef"/><path d="M430 190q60-34 130 6t150 24v60q-90 6-150-22t-130-20Z" fill="#c4b98d" opacity=".7"/><path d="M350 484q60-70 150-66t130 66Z" fill="#c9a878" opacity=".75"/>`;
 const net=mapDots(64,77,(x,y,z)=>`<path d="M${x*W} ${y*H}L${(x+(z-.5)*.7)*W} ${(y+(z*7%1-.5)*.8)*H}" stroke="#58606a" stroke-width=".7" opacity=".55"/>`)+mapDots(80,1311,(x,y,z)=>`<path transform="translate(${x*W} ${y*H})" d="M0-3.500 3 2H-3Z" fill="none" stroke="#333b44" stroke-width=".9"/>`)+mapDots(9,91,(x,y,z)=>`<path d="M${x*W} ${y*H}l${90*z-20} 60 70-20" fill="none" stroke="#5fae7a" stroke-width="1.200" opacity=".8"/>`);
 const chip=(t,c)=>`<span style="background:${c||'#33415c'}">${t}</span>`,rw=(n,t,c)=>`<div class="rw"><i>${n}</i><em style="color:${c}">${t}</em><span class="sb2">Select</span></div>`;
 const e=mk('win nav',`<div class="tb"><span style="width:15px;height:15px">${IC.nav}</span>Navigraph Charts${CAP}</div><div class="ra">${['<circle cx="11" cy="11" r="6"/><path d="m15.500 15.500 4.500 4.500"/>','<path d="M4 15 20 9M7 14l-3-4M4 19h16"/>','<circle cx="12" cy="6" r="2.500"/><path d="M12 9v11M7 11h10M8 20h8"/>','<path d="m9 4 6 0-1 6 3 3H7l3-3ZM12 13v7"/>'].map((p,i)=>`<div class="${i==1?'on':''}">${ICON(p)}</div>`).join('')}</div>
 <div class="sd"><div style="display:flex;justify-content:space-between"><span class="q">Unload</span><span class="q">Hide</span></div><h3>Flight</h3><div class="lb">Flight Name</div><div class="q w">LOWW to EDDH</div><div class="q w" style="text-align:center;margin-top:6px;font-weight:600">Distance 414 NM</div><div class="ln"><span>Flight Mode</span><b>IFR</b><u>VFR</u></div><div class="ln"><span>Cruising altitude</span><u style="flex:2;text-align:left;padding-left:8px">36000</u></div>
  <div class="hd2">Origin</div><div class="ap"><b>LOWW / VIE</b><small>Vienna, Austria</small></div>${rw(4,'Runways available','#4cc3f0')}${rw(21,'Departures available','#e06aa0')}<div class="hd2">Destination</div><div class="ap"><b>EDDH / HAM</b><small>Hamburg, Germany</small></div>${rw(4,'Runways available','#4cc3f0')}${rw(16,'Arrivals available','#8ccf6a')}</div>
 <div class="rt">${chip('LOWW','#178a7a')}${chip('RW29','#2aa3d8')}${chip('LANUX3C','#d0568f')}${chip('LANUX')}${chip('DCT')}${chip('VLM')}${chip('DCT')}${chip('HDO')}${chip('DCT')}${chip('RARUP')}${chip('RARUP4P','#6aa84f')}${chip('EDDH','#178a7a')}</div>
 <div class="mp"><svg viewBox="0 0 ${W} ${H}" width="${W}" height="${H}">${land}${net}<path d="M${P.map(p=>p.join(' ')).join('L')}" fill="none" stroke="#7b3fa0" stroke-width="7" stroke-linejoin="round" data-k="r"/>${WAY.map((w,i)=>{const[x,y]=P[i],l=w[0].length*8+10;return`<circle cx="${x}" cy="${y}" r="7" fill="#1d4f91" stroke="#fff" stroke-width="1.500"/><rect x="${x-l/2}" y="${y-29}" width="${l}" height="17" rx="3" fill="#1d4f91"/><text x="${x}" y="${y-16}" fill="#fff" font-size="12" text-anchor="middle" font-family="Consolas,monospace">${w[0]}</text>`}).join('')}<text x="${W-8}" y="${H-8}" text-anchor="end" font-size="10.500" fill="#e02020">NOT FOR NAVIGATIONAL USE</text></svg><div class="md"><b>IFR<br>HIGH</b>${ICON('<path d="M4 7h16M4 12h16M4 17h16"/>')}${ICON('<path d="m12 4 6 15-6-3-6 3Z" fill="currentColor"/>')}</div></div>
 <div class="pb"><div>Sync with Current Flight<s></s></div><p><b>LOWW</b><span>10-9 AIRPORT</span><b>EDDH</b><span>10-9 AIRPORT</span></p></div>`,1000,640);return e}

/* ---------- Volanta: its map with the active flight ---------- */
function Volanta(){const W=940,H=520,P=WAY.map(([,x,y])=>[340+x*560,40+y*430]);
 const e=mk('win vol',`<div class="tb">${CAP}</div><div class="nv"><b>VOLANTA</b><i>Map</i><span>Flights</span><span>Aircraft</span><span>Activities</span><span>Schedules</span><em data-k="z">18:45Z</em>${ICON('<circle cx="11" cy="11" r="6"/><path d="m15.500 15.500 4.500 4.500"/>')}${IC.gear}</div>
 <div class="mp"><svg viewBox="0 0 ${W} ${H}" width="${W}" height="${H}"><rect width="${W}" height="${H}" fill="#161616"/><path d="M300 0h260l-14 40-44-8-22 34-52-20-30 40-40-14-20 44-38 10V0ZM760 0h180v36l-70 22-60-14Z" fill="#0c0c0c"/><g fill="none" stroke="#3a3a3a" stroke-width="1.100"><path d="M380 120q30 90 10 160t60 120l100 20 40 100M590 230l80-40 90 40 60 90-60 50-90-30-60-50ZM820 320l60 90-80 60-120-10M520 90q60 40 160 20t180 60"/></g>${[['Germany',470,250],['Czechia',690,280],['Poland',800,170],['Austria',700,440],['Denmark',430,46]].map(([n,x,y])=>`<text x="${x}" y="${y}" fill="#5c5c5c" font-size="12" text-anchor="middle">${n}</text>`).join('')}<path d="M${P.map(p=>p.join(' ')).join('L')}" fill="none" stroke="#7a35b8" stroke-width="2"/>${mapDots(17,4211,(x,y,z)=>`<path transform="translate(${330+x*590} ${20+y*480}) rotate(${z*360})" d="M0-6 1.500-1 6 2v1.500L1.500 2 1 5 2.500 6.500H-2.500L-1 5-1.500 2-6 3.500V2L-1.500-1Z" fill="${z>.75?'#ddd':'#4d7fe0'}"/>`)}</svg>
 <div class="ac"><h4>Your active flight</h4><h2>WPT214</h2><p>WP214 • A320 • D-AWPT</p><div class="ta"><b>FLIGHT PLAN</b><span>STATISTICS</span><span>NOTES</span></div><dl><dt>D-AWPT</dt><dd>A320 - Westport Virtual</dd><dt>Vienna International Airport</dt><dd>LOWW/VIE</dd><dt>Hamburg Airport</dt><dd>EDDH/HAM</dd><dt>Hannover Airport</dt><dd>EDDV/HAJ</dd></dl></div></div>`,940,600);
 e.set=o=>txt(e.k.z,o.z||'18:45Z');return e}
// its notice: a plain message box of Windows
function UpdBox(){const e=mk('win dlg upd',`<div class="tb">Volanta<div class="cap"><i style="visibility:hidden"></i><i style="visibility:hidden"></i><i></i></div></div><div class="qi">i</div><div class="f" style="left:74px;top:56px;font-size:15px">An update is ready to install.</div><div class="f" style="left:74px;top:82px;font-size:13px">Restart Volanta now?</div><div class="ftb"></div><div class="bt p" style="right:132px;top:126px;width:112px;height:28px;line-height:26px">Restart now</div><div class="bt" style="right:14px;top:126px;width:112px;height:28px;line-height:26px" data-k="ok">Later</div>`,420,166);e.set=()=>{};return e}

/* ---------- TrackIR ---------- */
function TrackIR(){let g='';const cx=330,cy=212;for(let i=-9;i<=9;i++){g+=`<path d="M${cx+i*44} -10Q${cx+i*52} ${cy} ${cx+i*44} 440" /><path d="M-10 ${cy+i*40}Q${cx} ${cy+i*47} 670 ${cy+i*40}"/>`}
 let h='';for(let i=1;i<=6;i++){const w=78*i/6;h+=`<ellipse cx="${cx}" cy="${cy-14}" rx="${w}" ry="104"/>`}for(let i=-6;i<=6;i++){const y=i*15.500,w=78*Math.sqrt(Math.max(0,1-(y/104)**2));h+=`<path d="M${cx-w} ${cy-14+y}q${w} 13 ${2*w} 0"/>`}
 const mini=(t,y,b)=>`<g transform="translate(560 ${y})"><rect width="84" height="80" fill="#262626" stroke="#8a8a8a"/><rect width="84" height="14" fill="#7d7f81"/><text x="42" y="11" font-size="10" text-anchor="middle" fill="#fff" stroke="none">${t}</text>${b}</g>`,hd='<g fill="none" stroke="#e59b32" stroke-width=".8"><ellipse cx="42" cy="46" rx="18" ry="25"/><ellipse cx="42" cy="46" rx="9" ry="25"/><path d="M24 46q18 6 36 0M27 34q15 5 30 0M27 58q15 5 30 0"/></g>';
 const e=mk('win tir',`<div class="top"><b></b><span>TrackIR 5</span>${CAP}</div><div class="l"><h2>TRACKIR</h2><dl><dt>Device</dt><dd>TrackIR 5</dd><dt>Profile</dt><dd>Default</dd><dt>Title</dt><dd data-k="t">None.</dd></dl><h5>Basic Settings</h5><div class="fs"><i class="o">TrackClip</i><i>TrackClipPro</i><p>Speed <u><b style="left:12%"></b></u></p><p>Smooth <u><b style="left:30%"></b></u></p></div><h5>Advanced Settings</h5><div class="tt"><b>Profiles</b><span>Titles</span><span>Camera</span></div><div class="cu"><svg viewBox="0 0 220 110" width="220" height="110"><path d="M0 22h220M0 44h220M0 66h220M0 88h220M37 0v110M73 0v110M146 0v110M183 0v110" stroke="#4c4c4c" fill="none"/><path d="M110 0v110" stroke="#aaa"/><path d="M8 108 44 78 82 100 104 104H116L138 100 176 78 212 108" fill="none" stroke="#e59b32" stroke-width="1.400"/></svg></div></div>
 <div class="r"><svg viewBox="0 0 660 440" width="100%" height="100%" preserveAspectRatio="xMidYMid slice"><g fill="none" stroke="#3c3c3c" stroke-width=".8">${g}</g><path d="M${cx} 0v440M0 ${cy}h660" stroke="#b9b9b9" stroke-width="1.600"/><g data-k="hd"><ellipse cx="${cx}" cy="${cy-14}" rx="78" ry="104" fill="#8d6d5c" opacity=".78"/><g fill="none" stroke="#e59b32" stroke-width=".9">${h}</g></g><g stroke="none">${mini('Camera',14,'<g fill="#e8e8e8"><circle cx="34" cy="40" r="2.500"/><circle cx="51" cy="39" r="2.500"/><circle cx="43" cy="55" r="2.500"/></g>')}${mini('Left',104,hd)}${mini('Top',194,hd)}${mini('Front',284,hd)}</g></svg></div>`,780,484);
 e.set=o=>{txt(e.k.t,o.on?'Microsoft Flight Simulator':'None.');const a=Math.sin((o.t||0)*.9)*5,b=Math.sin((o.t||0)*.57)*3;e.k.hd.setAttribute('transform',`translate(${a.toFixed(2)} ${b.toFixed(2)})`)};return e}

/* ---------- FSRealistic: the list of effects ---------- */
function FsReal(){const L=[['Airframe wind',1],['Auto speedbrake',0],['Brakes',1],['Cockpit ambiance',1],['Crash screaming',0],['Engine vibrations',1],['Flaps drag',1],['Flaps lever',1],['Flaps stress',1],['Gear drag',1],['Ground effect',1],['Ground roll',1],['Landing claps',0],['Over G',1],['Overspeed',1],['Reverse thrust',1],['Sneezing',0],['Speedbrakes drag',1],['Stall buffet',1],['Touchdown',1]];
 const e=mk('win fsr',`<div class="hh"><s>×</s><s>–</s><b>FSRealistic</b></div><div class="tt"><b>Effects</b><span>Profile</span><span>Settings</span><span>About</span></div><div class="l"><div class="q">Profile cloud</div><div class="li">${L.map(([n,o],i)=>`<p class="${i==11?'s':''}">${n}${o?'<i></i>':''}</p>`).join('')}</div></div><div class="r"><div class="pc"></div><div class="ro"><b>About</b><span>Reset</span><span>Preview</span><u></u></div><p>Feel the surface under the wheels while rolling.</p><h5>Vibration</h5><div class="sl"><i style="left:58%"></i>60</div><h5>Sound</h5><div class="sl" style="text-align:left;padding-left:8px">Ground roll 2</div><div class="sl" style="margin-top:7px"><i style="left:30%"></i>35</div></div>`,470,480);e.set=()=>{};return e}

/* ---------- vPilot ---------- */
function VPilot(){const e=mk('win vp',`<div class="btns"><span data-k="c">Connect</span><span data-k="m" class="off">Mode C</span><span data-k="i" class="off">Ident</span><span>Settings</span><span style="margin-left:auto;padding:0 9px">–</span><span class="x">X</span></div>
 <div class="left"><b>Controllers In Range:</b><div>Center</div><i data-k="ctr"></i><div>Approach/Departure</div><i data-k="app"></i><div>Tower</div><i data-k="twr"></i><div>Ground</div><div>Clearance Delivery</div><div>ATIS</div><i data-k="ati"></i><div>Observers</div></div><div class="msg"><div class="t"><b>Messages</b></div><pre data-k="pre"></pre></div><div class="cmd"></div>`,680,380);
 e.set=o=>{const s=o.st||0,h=o.h||'20:57';for(const q of['c'])cls(e.k[q],'act',s==2);txt(e.k.c,s==2?'Disconnect':'Connect');cls(e.k.m,'off',s!=2);cls(e.k.i,'off',s!=2);
  txt(e.k.app,s==2?'LOWW_APP':'');txt(e.k.twr,s==2?'LOWW_TWR':'');txt(e.k.ati,s==2?'LOWW_ATIS':'');vis(e.k.app,s==2);vis(e.k.twr,s==2);vis(e.k.ati,s==2);vis(e.k.ctr,false);
  const z=o.z||'20:56';txt(e.k.pre,`[${z}:12] vPilot version 3.12.1\n[${z}:12] Attempting simulator connection...\n[${z}:14] Connected to simulator.`+(s>=1?`\n[${h}:38] Connecting to network...`:'')+(s==2?`\n[${h}:39] Connected to network.`:''))};return e}
function ConnectDlg(){const e=mk('win dlg',`<div class="tb">Connect<div class="cap"><i style="visibility:hidden"></i><i style="visibility:hidden"></i><i></i></div></div>
 <div class="f" style="top:49px">Recent Aircraft:</div><div class="in dd" style="top:46px"></div><div class="f" style="top:81px">Callsign:</div><div class="in" style="top:78px" data-k="a"></div><div class="f" style="top:113px">Type Code:</div><div class="in" style="top:110px;width:80px" data-k="b"></div><div class="f" style="top:145px">SelCal Code:</div><div class="in" style="top:142px;width:80px"></div>
 <div class="cb" style="top:180px"></div><div class="f" style="top:178px;left:38px">Connect in shared cockpit mode (observer mode)</div><div class="bt p" style="left:156px;top:212px" data-k="ok">Connect</div><div class="bt" style="left:252px;top:212px">Cancel</div>`,358,254);
 e.set=o=>{const f=o.f||0;txt(e.k.a,(o.a||'')+(f==1?'<span class="caret"></span>':''));txt(e.k.b,(o.b||'')+(f==2?'<span class="caret"></span>':''));cls(e.k.a,'fo',f==1);cls(e.k.b,'fo',f==2);cls(e.k.ok,'dn',o.dn)};return e}

/* ---------- Pegasus: its pages in the order a pilot meets them ---------- */
function Pegasus(){const row='<div class="route"><div><b>LOWW</b><small>Vienna</small></div><div style="color:#8f99a9">WPT214</div><div><b>EDDH</b><small>Hamburg</small></div></div>';
 const e=mk('win pg',`<div class="tb"><span style="width:15px;height:15px">${IC.pg}</span>Pegasus${CAP}</div><div class="hd"><div><b>Pilot</b><span data-k="who"></span></div><div class="rf" data-k="rf">${ICON('<path d="M19 12a7 7 0 1 1-2.200-5.100M19 4v4h-4"/>')}</div><div>Connected to<b style="font-size:13px">Microsoft Flight Simulator 2024</b></div><div>Connected to<b style="font-size:13px">vAMSYS Server</b></div></div>
 <div class="steps"><span data-k="s0">Pilot</span>›<span data-k="s1">Booking</span>›<span data-k="s2">Flight</span>›<span>PIREP</span></div>
 <div class="bd"><div data-k="N" class="mt"><b>No Flight</b><span>No bookings found. Make a booking on vAMSYS then click the refresh button.</span></div>
  <div data-k="P"><div class="ul"><span>WPT214</span><span>LOWW - EDDH</span><span>A320</span><span>19:15</span></div></div>
  <div data-k="A">${row}<div class="gd"><div>Aircraft<b>A320</b></div><div>Registration<b>D-AWPT</b></div><div>Callsign<b>WPT214</b></div><div>Flight Number<b>WP214</b></div><div>STD<b>19:15</b></div><div>ETD<b>19:15</b></div><div>STA<b>20:50</b></div><div>ETA<b>20:50</b></div></div></div>
  <div data-k="B"><div class="phase" data-k="ph"></div><div class="gd"><div>Altitude<b data-k="v1"></b></div><div>Ground Speed<b data-k="v2"></b></div><div>Heading<b data-k="v3"></b></div><div>Fuel<b data-k="v4"></b></div></div><div class="ev" data-k="ev"></div></div></div>
 <div class="ft"><div class="bt r" data-k="ca">Cancel</div><div class="bt" data-k="go"></div></div>
 <div class="nt" data-k="nt"><b>Not Logged In</b><p>This is a beta version of Pegasus.</p><div class="bt" data-k="co">Continue</div></div>`,860,480);
 // page: notice, none, pilot, booking, flight; q: how far the new page has faded in
 e.set=o=>{const g=o.page||'booking',k=e.k,q=o.q??1,f=g=='flight';for(const[n,x]of[['none','N'],['pilot','P'],['booking','A'],['flight','B']])fade(k[x],g==n||(g=='notice'&&n=='none')?(g==n?q:1):0,0);
  fade(k.nt,g=='notice'?1:o.nt??0,0);cls(k.co,'dn',o.dn&&g=='notice');cls(k.rf,'dn',o.dn&&g=='none');k.rf.firstChild.style.transform=`rotate(${(o.spin||0)*360}deg)`;
  txt(k.who,g=='notice'||g=='none'?'No booking':'WPT214 · LOWW to EDDH');['none|notice|pilot','booking','flight'].forEach((n,i)=>{const on=n.split('|').includes(g);txt(k['s'+i],on?`<b>${['Pilot','Booking','Flight'][i]}</b>`:['Pilot','Booking','Flight'][i])});
  vis(k.go,g!='none'&&g!='notice');vis(k.ca,g=='booking'||f);txt(k.go,f?'Complete Flight':g=='pilot'?'Next':'Start Flight');cls(k.go,'off',f);cls(k.go,'dn',o.dn&&(g=='pilot'||g=='booking'));
  if(f){const c=o.climb;txt(k.ph,c?'Climb':'Preflight');txt(k.v1,c?`${o.alt} ft`:'600 ft');txt(k.v2,c?`${o.gs} kt`:'0 kt');txt(k.v3,c?'305°':'164°');txt(k.v4,c?'5,020 kg':'6,900 kg');
   txt(k.ev,(c?[['18:52','Flight started'],['19:14','Off blocks'],['19:26','Take-off']]:[['18:52','Flight started']]).map(([a,b])=>`<p><span>${a}</span>${b}</p>`).join(''))}};return e}

/* ---------- the simulator's own screens ---------- */
function SimLoading(){const e=mk('ms',`<img src="film/loading.jpg" alt=""><div class="sh"></div><div class="pl"><div><span data-k="l"></span><span data-k="p"></span></div><u><i data-k="b"></i></u></div>`);
 e.set=o=>{txt(e.k.l,o.l||'Loading');txt(e.k.p,Math.floor(o.p)+'%');e.k.b.style.width=o.p+'%';e.k.p.parentNode.parentNode.style.opacity=o.o??1};return e}
function SimStand(){const st=['F 01','F 02','F 03','F 04','F 05','F 06','F 07'];
 const e=mk('mf',`<svg viewBox="0 0 1920 1080" style="position:absolute;inset:0"><rect width="1920" height="1080" fill="#101b28"/><path d="M-20 180 1960 -120V40L-20 350Z" fill="#26313d"/><path d="M-20 262 1960 -42" stroke="#7d8894" stroke-width="3" stroke-dasharray="46 34"/><path d="M-20 470 1960 170V1100H-20Z" fill="#1a2532"/><path d="M-20 505 1960 205" stroke="#a98a2f" stroke-width="3" fill="none"/><path d="M380 1100 L720 560 L860 535 L1000 1100Z" fill="#33404e"/><path d="M700 640 760 600 900 640 860 1100H560Z" fill="#3d4b5a"/><path d="M1240 1100 L1400 470 1540 450 1660 1100Z" fill="#33404e"/>
  <g stroke="#a98a2f" stroke-width="3" fill="none">${[[930,560],[985,690],[1035,820],[1085,950]].map(([x,y])=>`<path d="M${x} ${y} l130 -34 q60 -20 60 -120"/>`).join('')}</g>
  <g data-k="d">${[[930,560],[985,690],[1035,820],[1085,950]].map(([x,y],i)=>`<circle cx="${x}" cy="${y}" r="13" fill="${i==1?'#fff':'#5b8fd4'}" stroke="#0b1420" stroke-width="3"/>`).join('')}</g></svg>
  <div style="position:absolute;left:90px;top:120px;width:560px;background:rgba(9,17,28,.94);border:1px solid #2c3d52"><div style="padding:22px 28px;border-bottom:1px solid #2c3d52"><div style="font-size:17px;color:#8ea3ba">DEPARTURE</div><div style="font-size:34px;font-weight:600">LOWW</div><div style="font-size:18px;color:#c3cedb">Vienna International</div></div><div style="padding:16px 28px 6px;font-size:17px;color:#8ea3ba">PARKING</div>${st.map((s,i)=>`<div data-k="s${i}" style="padding:12px 28px;font-size:20px;display:flex"><span style="width:200px">GATE ${s}</span><span style="color:#8ea3ba">Medium</span></div>`).join('')}<div style="height:16px"></div></div>
  <div data-k="go" style="position:absolute;left:90px;top:672px;width:562px;padding:17px 0;text-align:center;font-size:23px;font-weight:600;background:#2f5fd0">Start Flight</div>`);
 e.set=o=>{for(let i=0;i<7;i++)e.k['s'+i].style.background=o.sel==i?'#2f5fd0':o.hov==i?'#1c2f49':'';e.k.go.style.background=o.dn?'#244aa6':'#2f5fd0';e.k.d.children[1].setAttribute('r',o.sel==3?18:13)};return e}

/* ---------- the simulator's window: loading, the stand picked, then the sim's own picture on the canvas ---------- */
function SimWin(){const e=mk('win sw',`<div class="tb"><span style="width:15px;height:15px">${IC.sim}</span>Microsoft Flight Simulator 2024${CAP}</div><div class="in"><div class="hi" data-k="h"></div></div>`,1240,730);
 e.load=SimLoading();e.stand=SimStand();e.k.h.append(e.stand,e.load);e.in=e.k.h.parentNode;
 // stage: 0 black, then the loading picture, the parking list, the sim; each fades over the one before
 e.set=o=>{fade(e.load,o.load||0,0);if(o.load)e.load.set({p:o.p,o:o.bar});fade(e.stand,o.park||0,0);if(o.park)e.stand.set(o)};return e}

/* ---------- wayPoint: a frame around the recording of its own page ---------- */
function WayPoint(video){const e=mk('win wp',`<div class="tb"><span style="width:16px;height:16px">${IC.wp}</span>wayPoint${CAP}</div>`,1240,863);e.append(video);return e}
