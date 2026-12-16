{
const $=s=>document.querySelector(s);
const NS='http://www.w3.org/2000/svg';
/* tiny element builder: no markup strings anywhere */
const h=(t,a={},...k)=>{const e=document.createElement(t);for(const[n,v]of Object.entries(a)){if(n.startsWith('on'))e.addEventListener(n.slice(2),v);else if(v===true)e.setAttribute(n,'');else if(v!==false&&v!=null)e.setAttribute(n,v)}e.append(...k.flat(Infinity).filter(x=>x!=null&&x!==false));return e};
const s=(t,a,...k)=>{const e=document.createElementNS(NS,t);for(const[n,v]of Object.entries(a))e.setAttribute(n,v);e.append(...k);return e};
const P=(d,f,st,w)=>s('path',{d,fill:f||'none',stroke:st||'none','stroke-width':w||1});
const T=(x,y,t,c,z)=>{const e=s('text',{x,y,fill:c,'font-size':z||9,'font-weight':700,'font-family':'Tahoma,sans-serif','text-anchor':'middle'});e.textContent=t;return e};
const win=(x,y,w,hh,c)=>[P(`M${x+2} ${y+2}h${w}v${hh}h-${w}z`,'#00000055'),P(`M${x} ${y}h${w}v${hh}h-${w}z`,'#fff','#222'),P(`M${x+1} ${y+1}h${w-2}v4h-${w-2}z`,c||'#1b3f9c')];
const cpp=()=>[P('M19 20h13v11h-13z','#1b5fa8','#0b2a4e'),T(25.5,28.5,'C++','#fff',7)];
const G={
 console:()=>[P('M2 4h28v22h-28z','#101010','#555',1.5),P('M6 10l4 4-4 4M12 19h7','none','#5cf06a',2)],
 game:()=>[P('M3 6h26v18h-26z','#1a1440','#111',1.5),P('M8 11h3v8h-3z','#ffd23c'),P('M22 9h3v8h-3z','#ff6a5a'),P('M14 14h4v4h-4z','#fff'),P('M10 24h12l3 5h-18z','#8a8a8a','#333')],
 winforms:()=>[...win(3,3,20,17),...win(10,11,19,17),P('M14 21h11v4h-11z','#d4d0c8','#333')],
 wpf:()=>[...win(3,4,25,23,'#7a2fb0'),P('M8 22l6-9 4 5 2-2 4 6z','#b98be0','#4a1a70')],
 avalonia:()=>[...win(3,4,25,23,'#0f7a8a'),P('M16 12a5.5 5.5 0 1 0 5.5 5.5v5h-2.5','none','#0f7a8a',2.4)],
 library:()=>[P('M4 6h6v22h-6z','#c33c2e','#3d0f0a'),P('M10 4h6v24h-6z','#2f7a3c','#0e2e14'),P('M16 8h5v20h-5z','#e0b030','#4d3a06'),P('M21 9l6-2 5 19-6 2z','#2f5fa8','#0f2448')],
 webapi:()=>[P('M4 5h24v7h-24zM4 13h24v7h-24zM4 21h24v7h-24z','#c9d2de','#333'),P('M7 8.5h3M7 16.5h3M7 24.5h3','none','#1e9c3a',2.4),P('M15 8.5h10M15 16.5h10M15 24.5h10','none','#667',1.4)],
 test:()=>[P('M12 3h8M13.500 3v9l-8 14q-1 3 2 3h17q3 0 2-3l-8-14v-9','#e8f4ff','#333',1.5),P('M9.500 20h13l3.500 6.500q0 1.500-1.500 1.500h-17q-1.500 0-1.500-1.500z','#4ec06a'),P('M12 23l3 3 5-6','none','#fff',2)],
 web:()=>[s('circle',{cx:16,cy:16,r:12.5,fill:'#4da3e8',stroke:'#0b2a4e'}),P('M8 8q5-1 7 3t-3 5q-2 5-6 2q-2-6 2-10zM18 19q6-3 9 0q-2 7-7 8q-3-4-2-8z','#4fae4a'),P('M3.500 16h25M16 3.500v25','none','#0b2a4e88')],
 component:()=>[P('M5 11l11-6 11 6v11l-11 6-11-6z','#f0c040','#5a4204',1.4),P('M5 11l11 6 11-6M16 17v11','none','#5a4204',1.4),P('M10.500 8l11 6','none','#fff8',2)],
 empty:()=>[P('M7 3h13l6 6v20h-19z','#fff','#333',1.3),P('M20 3v6h6','none','#333',1.3)]};
const art=(g,c)=>s('svg',{viewBox:'0 0 34 34','aria-hidden':'true'},...G[g](),...(c?cpp():[]));
const NET='C# (.NET)',MS='MSIL',NAT='Native C++',LL='LLVM',JS='JavaScript (Web)',CL=['LLVM (clang++)','GCC (g++)','MSVC'];
const tp=(n,g,cat,to,d,c)=>({n,g,cat,to,d,c:!!c});
const TS=[
 tp('Console Application','console','Console',[NET,MS,NAT,LL],'A simple program that runs in the terminal.'),
 tp('Game Development Application','game','Games',[NET,MS,NAT,LL],'A game with rendering, input handling and a game loop.'),
 tp('Windows Forms Application','winforms','Desktop',[NET],'A Windows desktop app with a form you can design.'),
 tp('WPF Application','wpf','Desktop',[NET,MS],'A Windows desktop app with XAML.'),
 tp('Avalonia UI Application','avalonia','Desktop',[NET,MS],'A desktop app for Windows, Linux and macOS.'),
 tp('Web Site','web','Web',[JS],'A browser web site compiled to JavaScript. F5 previews it.'),
 tp('Web API','webapi','Web',[NET],'A REST service on ASP.NET Core.'),
 tp('Class Library','library','Library',[NET,MS,NAT,LL],'Reusable code that other projects can reference.'),
 tp('Unit Test Project','test','Testing',[NET,MS],'Tests for your code, with the test framework set up.'),
 tp('NewCOM Component','component','Library',[NET,MS,NAT,...CL],'A cross-platform component usable from BasicLang and C++.'),
 tp('C++ Console App','console','Console',CL,'A native C++ command-line program.',1),
 tp('C++ Game (VGS Engine)','game','Games',CL,'A native C++ game using the Visual Game Studio engine.',1),
 tp('C++ Static Library','library','Library',CL,'A native library other C++ projects can link.',1)];
const REC=[['Breakout','C:\\Projects\\Breakout','Today'],['LoginSample','C:\\Projects\\LoginSample','Yesterday'],['TileEditor','C:\\Projects\\TileEditor','3 days ago'],['PortfolioSite','C:\\Projects\\PortfolioSite','Last week']];
const st={d:'A',m:'proj',dark:false,tab:0,t:TS[0],to:NET,lang:'All',cat:'All',view:'big',step:1,name:'Game1',sol:'Arcade',more:false};
const SAY={
 A:['Visual Basic 6','The banner, the New / Existing / Recent tabs and one big list of icons. Name, folder and compiler sit at the bottom left, where the real one had empty space.'],
 B:['Code::Blocks','Kinds on the left, a category filter, large icons or a list, and the numbered steps. Go opens a second page for the name and settings. Click Go to see it.'],
 C:['Visual C++ 6','Everything in one window: templates on the left, name and settings on the right, and a choice between a new solution and the open one. No second page at all.']};
const set=o=>{Object.assign(st,o);draw()};
const pick=t=>set({t,to:t.to.includes(st.to)?st.to:t.to[0]});
const opt=(v,cur)=>h('option',{value:v,selected:v===cur},v);
const sel=(id,label,vs,cur,f)=>{const e=h('select',{id,'aria-label':label,onchange:x=>f(x.target.value)},vs.map(v=>opt(v,cur)));return e};
const inp=(id,label,k)=>{const e=h('input',{id,'aria-label':label,oninput:x=>{st[k]=x.target.value;const p=$('#path');if(p)p.textContent=path()}});e.value=st[k];return e};
const btn=(t,f,c)=>h('button',{class:'b '+(c||''),onclick:f||(()=>{})},t);
const ck=(t,on)=>h('label',{class:'ck'},h('input',{type:'checkbox',checked:on}),t);
const path=()=>st.m==='sol'?`C:\\Projects\\${st.sol}\\${st.name}`:st.m==='add'?`C:\\Projects\\Arcade\\${st.name}`:`C:\\Projects\\${st.name}`;
const shown=()=>TS.filter(t=>(st.lang==='All'||(st.lang==='C++'?t.c||t.to.includes(CL[0]):!t.c))&&(st.cat==='All'||t.cat===st.cat));
const items=cls=>h('div',{class:'in ic '+cls,role:'listbox','aria-label':'Templates'},shown().map(t=>h('button',{class:'it'+(t===st.t?' s':''),role:'option','aria-selected':String(t===st.t),onclick:()=>pick(t),ondblclick:()=>st.d==='B'&&set({step:2})},art(t.g,t.c),h('span',{},t.n))));
const recent=()=>h('div',{class:'in ic small',style:'height:100%'},REC.map(r=>h('button',{class:'rec'},art('winforms'),h('span',{},h('b',{},r[0]),' ',r[1]),h('span',{},r[2]))));
const exist=()=>h('div',{class:'col',style:'height:100%'},h('div',{class:'row'},'Look in:',sel('look','Look in',['Projects','Documents'],'Projects',()=>{})),h('div',{class:'in ic small',style:'flex:1'},['Breakout.blsln','LoginSample.blsln','TileEditor.blproj'].map(x=>h('button',{class:'it'},art('empty'),h('span',{},x)))),h('div',{class:'f'},h('span',{},'Files of type:'),sel('ft','Files of type',['Projects and solutions (*.blsln; *.blproj)'],'',()=>{})));
const to=()=>sel('to','Compile to',st.t.to,st.to,v=>set({to:v}));
const loc=()=>{const e=h('input',{id:'loc','aria-label':'Folder',readonly:st.m==='add'});e.value=st.m==='add'?'C:\\Projects\\Arcade':'C:\\Projects';return h('div',{class:'br'},e,btn('…'))};
const title=()=>({proj:'New Project',sol:'New Solution',add:'Add New Project to Solution'})[st.m];
const fields=()=>h('div',{class:'f'},st.m==='sol'&&[h('span',{},'Solution:'),inp('sol','Solution name','sol')],h('span',{},'Name:'),inp('name','Project name','name'),h('span',{},'Folder:'),loc(),h('span',{},'Compile to:'),to());
const tabs=()=>h('div',{class:'tabs',role:'tablist'},['New','Existing','Recent'].map((t,i)=>h('button',{class:i===st.tab?'on':'',role:'tab','aria-selected':String(i===st.tab),onclick:()=>set({tab:i})},t)));
const extra=()=>st.m==='proj'?[ck('Create a folder for the solution',true),ck('Create a Git repository',true)]:st.m==='sol'?[ck('Create a Git repository',true)]:[];

const banner=()=>{const g=s('svg',{viewBox:'0 0 540 78',preserveAspectRatio:'xMidYMid slice',class:'ban',role:'img','aria-label':'Visual Game Studio banner'});
 const d=s('linearGradient',{id:'bg',x1:0,x2:1,y1:0,y2:.4},s('stop',{offset:0,'stop-color':'#c9b45a'}),s('stop',{offset:.45,'stop-color':'#6f8fb8'}),s('stop',{offset:1,'stop-color':'#4a3f8c'}));
 g.append(s('defs',{},d),s('rect',{width:540,height:78,fill:'url(#bg)'}),
  P('M-10 88L70 -10h70L70 88z','#ffffff2e'),P('M330 88L420 -10h34L372 88z','#ffffff22'),
  s('g',{transform:'translate(26 14) skewX(-14)'},...win(0,0,58,40),P('M8 14h24v5h-24zM8 24h34v5h-34z','#d4d0c8','#333')),
  s('g',{transform:'translate(438 12) skewX(-14)'},P('M0 0h70v48h-70z','#15103a','#000'),P('M8 12h6v22h-6z','#ffd23c'),P('M56 8h6v22h-6z','#ff6a5a'),P('M32 22h8v8h-8z','#fff')));
 const a=T(262,34,'Visual Game Studio','#fff',25),b=T(262,58,'BasicLang and C++','#fff',14);for(const e of[a,b]){e.setAttribute('paint-order','stroke');e.setAttribute('stroke','#1b1740');e.setAttribute('stroke-width',4)}
 g.append(a,b);return g};

const V={
A:()=>[560,[banner(),h('div',{style:'padding:8px 8px 6px'},tabs(),h('div',{class:'page'},
  h('div',{style:'height:212px;display:grid'},st.tab===0?items('big'):st.tab===1?exist():recent()),
  h('div',{class:'row',style:'align-items:flex-start;gap:18px;margin-top:12px'},
   h('div',{class:'col',style:'flex:1'},st.tab===0&&[fields(),h('div',{class:'dim desc'},st.t.d)]),
   h('div',{class:'col'},btn('Open',0,'def'),btn('Cancel'),btn('Help')))),
  st.m==='proj'&&h('div',{style:'padding:9px 2px 2px'},ck('Don’t show this dialog when the IDE starts',false)))]],
B:()=>st.step===1?[620,[h('div',{style:'padding:10px;display:grid;grid-template-columns:104px minmax(0,1fr) 92px;gap:10px'},
  h('div',{class:'in list',style:'height:314px'},[['All','All projects'],['BasicLang','BasicLang'],['C++','C++']].map(([k,t])=>h('button',{class:st.tab===0&&st.lang===k?'s':'',onclick:()=>set({lang:k,tab:0})},t)),h('button',{class:st.tab===1?'s':'',onclick:()=>set({tab:1})},'Existing'),h('button',{class:st.tab===2?'s':'',onclick:()=>set({tab:2})},'Recent')),
  h('div',{class:'col',style:'height:314px'},st.tab===0?[h('div',{class:'row'},'Category:',sel('cat','Category',['All','Console','Desktop','Games','Library','Testing','Web'],st.cat,v=>set({cat:v}))),h('div',{style:'flex:1;display:grid;min-height:0'},items(st.view))]:h('div',{style:'flex:1;display:grid;min-height:0'},st.tab===1?exist():recent())),
  h('div',{class:'col'},btn(st.tab===0?'Go':'Open',()=>st.tab===0&&set({step:2}),'def'),btn('Cancel'),h('span',{style:'flex:1'}),
   h('fieldset',{},h('legend',{},'View as'),h('div',{class:'col'},[['big','Large icons'],['small','List']].map(([k,t])=>h('label',{class:'ck'},h('input',{type:'radio',name:'vw',checked:st.view===k,onchange:()=>set({view:k})}),t)))))),
  h('div',{style:'padding:0 10px 10px'},h('div',{class:'tip',style:'margin-bottom:9px'},st.t.n,': ',st.t.d),h('div',{class:'et'}),h('div',{style:'margin-top:8px;line-height:1.5'},h('div',{},'1. Choose a kind of project on the left'),h('div',{},'2. Select a template (filter by category if needed)'),h('div',{},'3. Press Go')))]]
 :[620,[h('div',{style:'display:grid;grid-template-columns:150px minmax(0,1fr)'},side(),
  h('div',{class:'col',style:'padding:18px;gap:12px;min-height:350px'},h('b',{style:'font-size:15px'},st.t.n),h('div',{},'Choose a name and where to put it.'),fields(),...extra(),h('div',{class:'dim'},'It will be created in:',h('div',{id:'path',class:'tip'},path())))),
  h('div',{class:'et'}),h('div',{class:'row',style:'justify-content:flex-end;padding:10px'},btn('< Back',()=>set({step:1})),btn('Create',0,'def'),btn('Cancel'))]],
C:()=>[660,[h('div',{style:'padding:8px'},tabs(),h('div',{class:'page'},st.tab!==0?h('div',{style:'height:330px;display:grid'},st.tab===1?exist():recent()):
  h('div',{style:'display:grid;grid-template-columns:minmax(0,1.15fr) minmax(0,1fr);gap:16px'},
   h('div',{class:'col',style:'height:330px'},h('div',{class:'row'},'Show:',sel('lang','Language',['All','BasicLang','C++'],st.lang,v=>set({lang:v}))),h('div',{style:'flex:1;display:grid;min-height:0'},items('small')),h('div',{class:'dim desc'},st.t.d)),
   h('div',{class:'col'},h('label',{for:'name'},'Project name:'),inp('name','Project name','name'),h('span',{},'Folder:'),loc(),h('span',{},'Compile to:'),to(),
    h('fieldset',{},h('legend',{},'Solution'),h('div',{class:'col'},[['proj','Create with the project’s name'],['sol','Create new:'],['add','Add to the open solution (Arcade)']].map(([k,t])=>[h('label',{class:'ck'},h('input',{type:'radio',name:'sm',checked:st.m===k,onchange:()=>set({m:k})}),t),k==='sol'&&st.m==='sol'&&inp('sol','Solution name','sol')]))),
    ...(st.m==='add'?[]:[ck('Create a Git repository',true)]),h('div',{id:'path',class:'tip'},path())))),
  h('div',{class:'row',style:'justify-content:flex-end;margin-top:10px'},btn('OK',0,'def'),btn('Cancel')))]]};
const side=()=>{const g=s('svg',{viewBox:'0 0 150 350',preserveAspectRatio:'xMidYMid slice',style:'width:100%;height:100%;display:block','aria-hidden':'true'},s('rect',{width:150,height:350,fill:'#1b3f7a'}),P('M0 260L150 120v230h-150z','#2f66b0'),P('M0 320L150 210v140h-150z','#4d8ad0'));const k=art(st.t.g,st.t.c);k.setAttribute('x',35);k.setAttribute('y',34);k.setAttribute('width',80);k.setAttribute('height',80);g.append(k);return g};

const seg=(id,ps,cur,f)=>$(id).replaceChildren(...ps.map(([k,t])=>h('button',{'aria-pressed':String(k===cur),onclick:()=>f(k)},t)));
const fit=()=>{const w=Number(st.w),a=document.querySelector('.stage').clientWidth-40,z=Math.min(1.25,a/w);$('#dlg').style.transform=`scale(${z})`;$('#fit').style.width=w*z+'px';$('#fit').style.height=$('#dlg').offsetHeight*z+'px'};
function draw(){
 const keep=document.activeElement?.id,sc=document.querySelector('.ic')?.scrollTop||0;
 seg('#dirs',[['A','Visual Basic 6'],['B','Code::Blocks'],['C','Visual C++ 6']],st.d,k=>set({d:k,step:1,tab:0,cat:'All',lang:'All'}));
 seg('#mode',[['proj','New Project'],['sol','New Solution'],['add','Add to Solution']],st.m,k=>set({m:k}));
 seg('#shade',[[false,'Light'],[true,'Dark']],st.dark,k=>set({dark:k}));
 $('#say').replaceChildren(h('b',{},SAY[st.d][0]),h('div',{},SAY[st.d][1]));
 const[w,k]=V[st.d]();st.w=w;const d=$('#dlg');d.className=st.dark?'dark':'';d.style.width=w+'px';
 d.replaceChildren(h('div',{class:'ttl'},h('span',{},title()),h('div',{class:'wb'},'?'),h('div',{class:'wb'},'×')),...k);
 const l=document.querySelector('.ic');if(l)l.scrollTop=sc;if(keep&&$('#'+keep))$('#'+keep).focus({preventScroll:true});fit();}
draw();const ro=new ResizeObserver(fit);ro.observe(document.querySelector('.stage'));
}