{
const $=s=>document.querySelector(s);
/* every piece of markup goes through the sanitiser */
const put=(el,s)=>el.replaceChildren(DOMPurify.sanitize(s,{RETURN_DOM_FRAGMENT:true}));
const st={d:'B',v:'code',dark:false,side:0,split:false,qo:false,bottom:0};
const D={
 A:['Visual Basic 6','Closest to the real VB6. Toolbox on the left, Project and Properties on the right, always visible. There is no side bar: Search, Git and Extensions open as ordinary tool windows.'],
 B:['Workbench 6','VS Code’s layout drawn with VS 6.0 parts. The side bar becomes the Visual C++ 6 workspace window, and its tabs are the VS Code views. Toolbox and Properties appear when a form is open.'],
 C:['Classic finish','Today’s layout with the activity bar kept. Gains the icon toolbars, small type and tight spacing, with thin flat lines in place of bevels. The smallest change and the least 6.0.']};
const doc16='<path d="M3 1h7l3 3v11H3z" fill="#fff" stroke="#333"/>';
const I={
 page:doc16+'<path d="M10 1v3h3" fill="none" stroke="#333"/>',
 open:'<path d="M1 4h5l1 2h6v8H1z" fill="#e8b93c" stroke="#6b4e00"/><path d="M1 14l3-6h12l-3 6z" fill="#ffe08a" stroke="#6b4e00"/>',
 save:'<path d="M1.5 1.5h13v13h-13z" fill="#2f5fa8" stroke="#14284a"/><path d="M4 2h8v5H4z" fill="#fff"/><path d="M5 10h6v4H5z" fill="#cfd6e2"/>',
 saveall:'<path d="M4.5 1.5h10v10h-10z" fill="#2f5fa8" stroke="#14284a"/><path d="M1.5 4.5h10v10h-10z" fill="#2f5fa8" stroke="#14284a"/><path d="M3 5h7v4H3z" fill="#fff"/><path d="M4 11h5v3H4z" fill="#cfd6e2"/>',
 cut:'<path d="M5 1l5 9M11 1L6 10" stroke="#888" stroke-width="1.6"/><circle cx="5" cy="12" r="2" fill="none" stroke="#2f5fa8" stroke-width="1.5"/><circle cx="11" cy="12" r="2" fill="none" stroke="#2f5fa8" stroke-width="1.5"/>',
 copy:'<path d="M1.5 1.5h8v10h-8z" fill="#fff" stroke="#1b3f86"/><path d="M6.5 4.5h8v10h-8z" fill="#fff" stroke="#1b3f86"/><path d="M8 7h5M8 9h5M8 11h5" stroke="#1b3f86"/>',
 paste:'<path d="M1.5 2.5h10v12h-10z" fill="#b98a3a" stroke="#5a3d08"/><path d="M4 1h5v3H4z" fill="#d7d7d7" stroke="#444"/><path d="M6.5 6.5h8v8h-8z" fill="#fff" stroke="#1b3f86"/>',
 undo:'<path d="M3 3v6h6L6.5 6.500c3-2 6 0 5.5 5.5 3-6-2-10-7-7z" fill="#3f74c4"/>',
 redo:'<path d="M13 3v6H7l2.500-2.500c-3-2-6 0-5.500 5.500-3-6 2-10 7-7z" fill="#3f74c4"/>',
 find:'<path d="M2 6h4v8H1zM10 6h4l1 8h-5zM6 7h4v3H6z" fill="#555"/><path d="M3 3h3v3H3zM10 3h3v3h-3z" fill="#8a8a8a"/>',
 split:'<path d="M1.5 2.5h13v11h-13z" fill="#fff" stroke="#333"/><path d="M2 3h12v2H2z" fill="#2f5fa8"/><path d="M8 5v8" stroke="#333"/>',
 build:'<path d="M2 2h12v3H2zM3 6h10v3H3zM4 10h8v4H4z" fill="#d8b24a" stroke="#5a3d08" stroke-width=".8"/>',
 play:'<path d="M4 2l9 6-9 6z" fill="#2a9d4a"/>',pause:'<path d="M4 3h3v10H4zM9 3h3v10H9z" fill="#4a75bb"/>',stop:'<path d="M3.5 3.5h9v9h-9z" fill="#c63a28"/>',
 over:'<path d="M2 9c0-7 10-7 11-1" fill="none" stroke="#3f74c4" stroke-width="1.8"/><path d="M15.500 6l-2 5-4-3z" fill="#3f74c4"/><circle cx="7" cy="12" r="1.8" fill="#c63a28"/>',
 into:'<path d="M8 1v7" stroke="#3f74c4" stroke-width="2"/><path d="M4.500 6h7L8 10.500z" fill="#3f74c4"/><circle cx="8" cy="13" r="1.8" fill="#c63a28"/>',
 out:'<path d="M8 10V4" stroke="#3f74c4" stroke-width="2"/><path d="M4.500 5.500h7L8 1z" fill="#3f74c4"/><circle cx="8" cy="13" r="1.8" fill="#c63a28"/>',
 proj:'<path d="M1.5 3.5h13v10h-13z" fill="#fff" stroke="#333"/><path d="M2 4h12v2H2z" fill="#2f5fa8"/><path d="M4 8h3v3H4z" fill="#b5301f"/><path d="M9 8h3v3H9z" fill="#e8b93c"/>',
 form:'<path d="M1.5 2.5h13v11h-13z" fill="#d4d0c8" stroke="#333"/><path d="M2 3h12v2.5H2z" fill="#0a246a"/><path d="M4 8h8v3H4z" fill="#fff" stroke="#777" stroke-width=".7"/>',
 mod:doc16+'<path d="M5 6h6M5 8h6M5 10h4M5 12h5" stroke="#2f5fa8"/>',
 folder:'<path d="M1.5 3.5h5l1 2h7v8h-13z" fill="#ffd970" stroke="#6b4e00"/>',
 git:'<path d="M4 5v6M12 7c0 3-5 2-8 4" fill="none" stroke="#8a8a8a" stroke-width="1.3"/><circle cx="4" cy="3.5" r="2" fill="#c63a28"/><circle cx="4" cy="12.5" r="2" fill="#3f74c4"/><circle cx="12" cy="5.5" r="2" fill="#2a9d4a"/>',
 bug:'<path d="M1 6l4 2M15 6l-4 2M1 13l4-2M15 13l-4-2M1 9.5h4M11 9.5h4" stroke="#8a8a8a"/><ellipse cx="8" cy="9" rx="3.6" ry="4.6" fill="#2a9d4a"/><circle cx="8" cy="4" r="2" fill="#145c28"/>',
 ext:'<path d="M1.5 8.5h6v6h-6zM8.5 8.5h6v6h-6zM1.5 1.5h6v6h-6z" fill="#8a6bb8" stroke="#3b2560"/><path d="M10 1h5v5h-5z" fill="#e8b93c" stroke="#6b4e00"/>',
 ptr:'<path d="M4 1l8 8H8l2 5-2 1-2-5-2 2z" fill="#fff" stroke="#222"/>',
 lbl:'<path d="M3 14L8 2l5 12M5 10h6" fill="none" stroke="#3f74c4" stroke-width="1.8"/>',
 txt:'<path d="M1.5 4.5h13v7h-13z" fill="#fff" stroke="#333"/><path d="M4 6v4M3 6h2M3 10h2" stroke="#222"/>',
 btn:'<path d="M1.5 4.5h13v7h-13z" fill="#d4d0c8" stroke="#333"/><path d="M4 8h8" stroke="#222" stroke-width="1.5"/>',
 chk:'<path d="M3.5 3.5h9v9h-9z" fill="#fff" stroke="#333"/><path d="M5 8l2 2.5L11 5" fill="none" stroke="#222" stroke-width="1.6"/>',
 rad:'<circle cx="8" cy="8" r="5" fill="#fff" stroke="#333"/><circle cx="8" cy="8" r="2" fill="#222"/>',
 lst:'<path d="M2.5 2.5h11v11h-11z" fill="#fff" stroke="#333"/><path d="M4 5h7M4 8h7M4 11h7" stroke="#2f5fa8"/>',
 cmb:'<path d="M1.5 4.5h13v7h-13z" fill="#fff" stroke="#333"/><path d="M10 5h4v6h-4z" fill="#d4d0c8"/><path d="M10.500 7h3L12 9.500z" fill="#222"/>',
 frm:'<path d="M4 4H2v9h12V4H9" fill="none" stroke="#8a8a8a"/><path d="M5.500 2.500h2v3h-2z" fill="#3f74c4"/>',
 pic:'<path d="M1.5 2.5h13v11h-13z" fill="#bfe0ff" stroke="#333"/><path d="M2 13l4-5 3 3 2-2 3 4z" fill="#1e8a3c"/><circle cx="11" cy="5.5" r="1.5" fill="#e8b93c"/>',
 tmr:'<circle cx="8" cy="9" r="5.5" fill="#fff" stroke="#333"/><path d="M8 9V5M8 9h3" stroke="#b5301f" stroke-width="1.4"/><path d="M6 1h4v2H6z" fill="#777"/>',
 grd:'<path d="M1.5 2.5h13v11h-13z" fill="#fff" stroke="#333"/><path d="M2 3h12v2.5H2z" fill="#d4d0c8"/><path d="M2 8h12M2 11h12M6 3v10M10 3v10" stroke="#888"/>'
};
const ic=n=>`<svg class="i" viewBox="0 0 16 16" aria-hidden="true">${I[n]}</svg>`;
const ib=(n,t,act,on)=>`<button class="ib${on?' on':''}" title="${t}" aria-label="${t}"${act?` data-a="${act}"`:''}>${ic(n)}</button>`;
const sep='<span class="sep"></span>', dd='<i class="up">▼</i>';
const wb=c=>`<span class="wb up">${c}</span>`;
const cap=(t,a)=>`<div class="cap${a?' act':''}"><span>${t}</span>${wb('×')}</div>`;
const pane=(t,body,style,a)=>`<div class="pane up" style="${style}">${cap(t,a)}${body}</div>`;

const files=[['proj','Breakout',0,1],['folder','Forms',1],['form','MainMenu.blform',2],['form','HighScores.blform',2],['folder','Modules',1],['mod','Ball.bas',2],['mod','Game.bas',2],['mod','Paddle.bas',2],['folder','Assets',1],['pic','bricks.png',2]];
const tree=()=>files.map(([i,n,l,b])=>`<div class="row${n==(st.v=='form'?'MainMenu.blform':'Game.bas')?' s':''}" style="padding-left:${4+l*15}px">${l<2?'<span class="tw">−</span>':''}${ic(i)}<span style="${b?'font-weight:700':''}">${n}</span></div>`).join('');
const lines=(a,f)=>a.map(f).join('');
const sides=[['folder','Files',tree],
 ['find','Search',()=>`<div class="in" style="height:22px;padding:5px 7px;margin:2px">speed</div><div class="row"><b>4 results in 2 files</b></div>`+lines([['Ball.bas','3'],['speed = speed * 1.05',''],['If speed > MaxSpeed Then',''],['speed = StartSpeed',''],['Paddle.bas','1'],['Private speed As Single','']],r=>`<div class="row">${r[1]?ic('mod'):'<span style="width:16px"></span>'}<span>${r[0].replace('>','&gt;')}</span><em>${r[1]}</em></div>`)],
 ['git','Git',()=>`<div class="in" style="height:40px;padding:5px 7px;margin:2px;color:var(--dim)">Message</div><div class="up" style="margin:4px 2px;padding:5px;text-align:center">Commit</div><div class="row"><b>Changes</b><em>3</em></div>`+lines([['Ball.bas','M'],['Game.bas','M'],['HighScores.blform','A']],r=>`<div class="row">${ic('page')}<span>${r[0]}</span><em>${r[1]}</em></div>`)],
 ['bug','Debug',()=>`<div class="row"><b>Variables</b></div>`+lines([['ball.X','312.5'],['ball.Y','188'],['lives','3'],['score','1250']],r=>`<div class="row" style="padding-left:14px"><span>${r[0]}</span><em>${r[1]}</em></div>`)+`<div class="row"><b>Call stack</b></div><div class="row s" style="padding-left:14px">Game.Update</div><div class="row" style="padding-left:14px">Game.Main</div>`],
 ['ext','Add-ins',()=>lines([['Dracula Theme','Installed'],['Rainbow CSV','Installed'],['GitLens','Available']],r=>`<div class="row" style="height:24px">${ic('ext')}<span>${r[0]}</span><em>${r[1]}</em></div>`)]];
const names=['Explorer','Search','Source Control','Run and Debug','Extensions'];

const src=`Module Game
    Private ball As New Ball()
    Private lives As Integer = 3

    ' One frame: move, bounce, score
    Public Sub Update(dt As Single)
        ball.Move(dt)

        If ball.Y > ScreenHeight Then
            lives = lives - 1
            ball.Reset()
        End If

        For Each brick As Brick In level.Bricks
            If brick.Hits(ball) Then
                score = score + brick.Points
                PlaySound("hit.wav")
            End If
        Next
    End Sub

    Public Sub Draw()
        ClearBackground(Color.Black)
        DrawText("Lives: " & lives, 10, 10, 20)
    End Sub
End Module`.split('\n');
const words=/\b(?:(Public|Sub|End|If|Then|As|New|Private|Module|For|Each|In|Next)|(Integer|Single|Ball|Brick|Color))\b/g;
const hi=l=>{const e=l.replace(/&/g,'&amp;').replace(/>/g,'&gt;');
 if(l.trim()[0]=="'")return`<span class="c">${e}</span>`;
 return e.split(/("[^"]*")/).map((p,i)=>i%2?`<span class="s2">${p}</span>`:p.replace(words,(m,k)=>`<span class="${k?'k':'y'}">${m}</span>`)).join('')};
const code=()=>`<pre class="code">${src.map((l,i)=>`<div${i==9?' class="cur"':''}><span class="g${i==14?' bp':''}">${i+1}</span><span class="t">${hi(l)||' '}</span></div>`).join('')}</pre>`;
const editor=()=>`<div class="col grow" style="gap:0"><div class="drop"><div class="combo in">${ic('mod')}Game${dd}</div><div class="combo in">Update${dd}</div></div><div class="doc in">${code()}</div></div>`;

const tools=[['ptr','Pointer'],['lbl','Label'],['txt','TextBox'],['btn','Button'],['chk','CheckBox'],['rad','RadioButton'],['lst','ListBox'],['cmb','ComboBox'],['frm','GroupBox'],['pic','PictureBox'],['grd','DataGridView'],['tmr','Timer']];
const toolGrid=()=>`<div class="tool2">${tools.map(([i,n],k)=>ib(i,n,'',k==3)).join('')}</div>`;
const toolList=()=>`<div class="body in">${tools.map(([i,n],k)=>`<div class="row${k==3?' s':''}" style="height:19px">${ic(i)}<span>${n}</span></div>`).join('')}</div>`;
const P=[['Appearance'],['BackColor','Control'],['Font','Segoe UI, 9pt'],['ForeColor','ControlText'],['Text','Start game',1],['Behavior'],['Enabled','True'],['TabIndex','0'],['Visible','True'],['Design'],['(Name)','btnStart'],['Layout'],['Anchor','Top, Left'],['Location','152, 96'],['Size','120, 32']];
const props=()=>`<div class="combo in" style="margin-bottom:3px"><b>btnStart</b> Button${dd}</div><div class="body in props">${P.map(r=>r[1]?`<div class="p${r[2]?' s':''}"><span>${r[0]}</span><span>${r[1]}</span></div>`:`<div class="gr">${r[0]}</div>`).join('')}</div>`;
const hs=[[149,93],[209,93],[269,93],[149,109],[269,109],[149,125],[209,125],[269,125]];
const canvas=()=>`<div class="canvas in"><div class="form"><div class="t2">Breakout</div><div class="dots"></div>
 <div class="w" style="left:148px;top:44px;font:700 20px Tahoma">BREAKOUT</div>
 <div class="w btn" style="left:152px;top:96px;width:120px;height:32px">Start game</div>
 <div class="w btn" style="left:152px;top:138px;width:120px;height:32px">High scores</div>
 <div class="w" style="left:76px;top:198px">Player name</div><div class="w tx" style="left:152px;top:192px;width:180px;height:24px">Player 1</div>
 <div class="w" style="left:152px;top:232px;display:flex;gap:5px;align-items:center">${ic('chk')}Play sound</div>
 ${hs.map(h=>`<span class="h" style="left:${h[0]}px;top:${h[1]}px"></span>`).join('')}</div></div>`;

const tabs=()=>`<div class="tabs">${[['mod','Game.bas','code'],['mod','Ball.bas','none'],['form','MainMenu.blform','form']].map(([i,n,v])=>`<button data-v="${v}" class="${v==st.v?'on':''}">${ic(i)}${n}<span class="x">×</span></button>`).join('')}</div>`;
const inForm=()=>st.d=='A'?canvas():`<div class="col" style="width:126px">${pane('Toolbox',toolList(),'flex:1')}</div>${canvas()}<div class="col" style="width:214px">${pane('Properties',props(),'flex:1',1)}</div>`;
const docs=()=>`<div class="pane up grow">${tabs()}<div class="hold" style="padding-top:${st.v=='code'?0:2}px">${st.v=='code'?editor()+(st.split?editor():''):inForm()}</div></div>`;
const B=[['Output','Build started: Breakout (Debug)\n  Compiling Ball.bas\n  Compiling Game.bas\n  Compiling Paddle.bas\nBuild succeeded, 0 errors, 1 warning  (2.1s)'],['Error List','Warning BL3012   Paddle.bas (18)   Variable “old” is never read'],['Terminal','PS C:\\Projects\\Breakout&gt; git status --short\n M Ball.bas\n M Game.bas\n A HighScores.blform\nPS C:\\Projects\\Breakout&gt; _'],['Find Results','Ball.bas(12):  speed = speed * 1.05\nBall.bas(13):  If speed &gt; MaxSpeed Then\nBall.bas(14):  speed = StartSpeed\nPaddle.bas(4):  Private speed As Single'],['Immediate','? ball.X\n 312.5\n? lives\n 3']];
const bottom=()=>{const b=B[st.bottom];return `<div class="pane up" style="height:152px;flex:none">${cap(b[0])}<div class="body in out">${b[1]}</div><div class="btabs">${B.map((x,i)=>`<button data-b="${i}" class="${i==st.bottom?'on':''}">${x[0]}</button>`).join('')}</div></div>`};
const side=()=>`<div class="pane up" style="flex:none;width:${st.d=='C'?216:246}px">${cap(st.d=='C'?names[st.side]:'Workspace: '+names[st.side],1)}<div class="body in">${sides[st.side][2]()}</div>${st.d=='B'?`<div class="btabs ico">${sides.map((s,i)=>`<button data-s="${i}" class="${i==st.side?'on':''}" title="${names[i]}" aria-label="${names[i]}">${ic(s[0])}${i==st.side?s[1]:''}</button>`).join('')}</div>`:''}</div>`;
const work=()=>`<div class="col grow">${docs()}${bottom()}</div>`;
const main=()=>{
 if(st.d=='A')return `<div class="pane up" style="width:62px;flex:none">${cap('')}${toolGrid()}</div>${work()}<div class="col" style="width:232px;flex:none">${pane('Project - Breakout',`<div class="body in">${tree()}</div>`,'height:236px;flex:none')}${pane('Properties',props(),'flex:1',1)}</div>`;
 const act=`<div class="act48">${sides.map((s,i)=>`<button data-s="${i}" class="${i==st.side?'on':''}" title="${names[i]}" aria-label="${names[i]}">${ic(s[0])}</button>`).join('')}</div>`;
 return (st.d=='C'?act:'')+side()+work();};
const quick=[['mod','Ball.bas','Modules'],['mod','Game.bas','Modules'],['mod','Paddle.bas','Modules'],['form','MainMenu.blform','Forms'],['form','HighScores.blform','Forms'],['pic','bricks.png','Assets'],['build','> Build: Build Project','Ctrl+Shift+B'],['play','> Debug: Start Debugging','F5'],['split','> View: Split Editor Right','Ctrl+\\'],['find','> Edit: Find in Files','Ctrl+Shift+F'],['git','> Git: Commit','']];
const qlist=f=>{f=f.toLowerCase();const cmd=f[0]=='>',q=f.replace(/^>\s*/,'');
 const r=quick.filter(x=>(x[1][0]=='>')==cmd&&x[1].toLowerCase().includes(q));
 return r.map((x,i)=>`<div class="row${i?'':' s'}">${ic(x[0])}<span>${x[1].replace('> ','')}</span><em>${x[2]}</em></div>`).join('')||'<div class="row">No match</div>'};
const toolbars=()=>`<div class="tbs"><div class="tb up">${ib('page','New')}${ib('open','Open')}${ib('save','Save')}${ib('saveall','Save All')}${sep}${ib('cut','Cut')}${ib('copy','Copy')}${ib('paste','Paste')}${sep}${ib('undo','Undo')}${ib('redo','Redo')}${sep}<button class="combo in" data-a="qo" style="width:210px;margin:0 4px">${ic('find')}<span style="color:var(--dim)">Go to file or command</span>${dd}</button>${ib('split','Split editor','split',st.split)}</div>
 <div class="tb up"><div class="combo in" style="width:82px">Debug${dd}</div>${sep}${ib('build','Build')}${sep}${ib('play','Start')}${ib('pause','Pause')}${ib('stop','Stop')}${sep}${ib('into','Step Into')}${ib('over','Step Over')}${ib('out','Step Out')}</div><div class="up grow"></div></div>`;
const status=`<div class="stat"><div class="in1 grow">Ready</div><div class="in1">0 errors, 1 warning</div><div class="in1">Ln 10, Col 13</div><div class="in1">Spaces: 4</div><div class="in1">UTF-8</div><div class="in1">BasicLang</div></div>`;
const seg=(el,items,key)=>put($(el),items.map(([v,t])=>`<button data-v="${v}" aria-pressed="${String(st[key])==v}">${t}</button>`).join(''));
const fit=()=>{const w=Math.max($('.stage').clientWidth-40,760),z=w/1280;$('#ide').style.transform=`scale(${z})`;$('#fit').style.cssText=`width:${w}px;height:${780*z}px`};
const draw=()=>{
 seg('#dirs',Object.entries(D).map(([k,v])=>[k,v[0]]),'d');seg('#views',[['code','Code'],['form','Form designer']],'v');seg('#shade',[['false','Light'],['true','Dark']],'dark');
 put($('#say'),`<b>${D[st.d][0]}${st.d=='B'?' (recommended)':''}.</b> ${D[st.d][1]}`);
 const e=$('#ide');e.className=st.d+(st.dark?' dark':'');
 put(e,`<div class="ttl">${ic('form')}<span>Breakout - Visual Game Studio - [${st.v=='code'?'Game.bas':'MainMenu.blform'}]</span>${wb('_')}${wb('□')}${wb('×')}</div>
 <div class="menu">${['File','Edit','View','Project','Build','Debug','Terminal','Tools','Window','Help'].map(m=>`<span><u>${m[0]}</u>${m.slice(1)}</span>`).join('')}</div>${toolbars()}<div class="main">${main()}</div>${status}
 ${st.qo?`<div id="qo" class="up2"><input id="qi" aria-label="Quick Open" placeholder="File name, or &gt; for commands"><div class="l in" id="ql">${qlist('')}</div></div>`:''}`);
 if(st.qo){$('#qi').focus({preventScroll:true});$('#qi').oninput=x=>put($('#ql'),qlist(x.target.value))}
};
const pick=(id,fn)=>{$(id).onclick=e=>{const b=e.target.closest('button');if(b){fn(b.dataset.v);draw()}}};
pick('#dirs',v=>st.d=v);pick('#views',v=>st.v=v);pick('#shade',v=>st.dark=v=='true');
$('#ide').onclick=e=>{
 if(e.target.closest('#qo'))return;
 const d=e.target.closest('button')?.dataset||{},was=st.qo;st.qo=false;
 if(d.a=='qo')st.qo=!was;else if(d.a=='split'){st.split=!st.split;st.v='code'}else if(d.s)st.side=+d.s;else if(d.b)st.bottom=+d.b;else if(d.v&&d.v!='none')st.v=d.v;else if(!was)return;
 draw()};
document.addEventListener('keydown',e=>{
 if(e.ctrlKey&&e.key.toLowerCase()=='p'){e.preventDefault();st.qo=true;draw();if(e.shiftKey){$('#qi').value='>';put($('#ql'),qlist('>'))}}
 else if(e.key=='Escape'&&st.qo){st.qo=false;draw()}});
const sizer=new ResizeObserver(fit);sizer.observe($('.stage'));
draw();fit();
}
