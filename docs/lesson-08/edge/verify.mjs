import { execFileSync, spawn } from 'node:child_process';
import assert from 'node:assert/strict';
import { mkdir, mkdtemp, readFile, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

assert.match(process.env.LESSON08_CATALOG ?? '', /^CemsL08Edge_[a-f0-9]{32}$/);
assert.match(process.env.LESSON08_BASE_URL ?? '', /^http:\/\/127\.0\.0\.1:\d+$/);

const profile = await mkdtemp(join(tmpdir(), 'CampusEvents-Edge-'));
const browser = spawn(process.env.LESSON08_EDGE, [
  '--headless=new', '--incognito', '--disable-gpu', '--no-first-run', '--remote-debugging-port=0',
  '--user-data-dir=' + profile, 'about:blank'
], { windowsHide: true, stdio: 'ignore' });
const sleep = ms => new Promise(resolve => setTimeout(resolve, ms));
async function until(fn, label) {
  for (let i = 0; i < 100; i++) {
    try { const value = await fn(); if (value) return value; } catch {}
    await sleep(100);
  }
  throw Error('Timed out: ' + label);
}
let ws;
try {
  const endpoint = 'http://127.0.0.1:' + (await until(async () =>
    (await readFile(join(profile, 'DevToolsActivePort'), 'utf8')).split('\n')[0], 'Edge DevTools'));
  const version = await (await fetch(endpoint + '/json/version')).json();
  console.log('Browser:', version.Browser);
  const target = (await (await fetch(endpoint + '/json/list')).json()).find(item => item.type === 'page');
  ws = new WebSocket(target.webSocketDebuggerUrl);
  await new Promise((resolve, reject) => {
    ws.addEventListener('open', resolve, { once: true });
    ws.addEventListener('error', reject, { once: true });
  });
  let sequence = 0;
  let documentResponse;
  const pending = new Map();
  let loaded = 0;
  const requests = [];
  ws.addEventListener('message', ({data}) => {
    const msg = JSON.parse(data);
    if (msg.method === 'Page.loadEventFired') loaded++;
    if (msg.method === 'Network.requestWillBeSent' && msg.params.type === 'Document') requests.push({ method: msg.params.request.method, path: new URL(msg.params.request.url).pathname, redirect: msg.params.redirectResponse?.status });
    if (msg.method === 'Network.responseReceived' && msg.params.type === 'Document') {
      documentResponse = msg.params.response;
    }
    if (msg.id) {
      const {resolve, reject} = pending.get(msg.id);
      pending.delete(msg.id);
      msg.error ? reject(Error(msg.error.message)) : resolve(msg.result);
    }
  });
  function cdp(method, params = {}) {
    return new Promise((resolve, reject) => {
      const id = ++sequence;
      pending.set(id, {resolve, reject});
      ws.send(JSON.stringify({id, method, params}));
    });
  }
  await cdp('Page.enable');
  await cdp('Network.enable');
  const base = process.env.LESSON08_BASE_URL;
  const expr = async expression => {
    const result = await cdp('Runtime.evaluate', {expression, returnByValue: true, awaitPromise: true});
    if (result.exceptionDetails) throw Error(result.exceptionDetails.exception?.description ?? 'Browser evaluation failed');
    return result.result.value;
  };
  const viewport = (width, height, mobile = false) => cdp('Emulation.setDeviceMetricsOverride',
    {width, height, deviceScaleFactor: 1, mobile});
  const navigate = async path => {
    const url = new URL(path, base).href;
    documentResponse = undefined;
    const {errorText} = await cdp('Page.navigate', {url});
    if (errorText) throw Error(errorText);
    await until(async () => documentResponse?.url === url &&
      await expr('location.href === ' + JSON.stringify(url) + ' && document.readyState === "complete"'), path);
    return documentResponse.status;
  };
  const clickNavigate = async (selector, expectedUrl) => {
    documentResponse = undefined;
    await expr('document.querySelector(' + JSON.stringify(selector) + ').click()');
    await until(async () => documentResponse?.url === expectedUrl &&
      await expr('location.href === ' + JSON.stringify(expectedUrl) + ' && document.readyState === "complete"'), expectedUrl);
    return documentResponse.status;
  };
  const key = async (name, code, vk, modifiers = 0) => {
    await cdp('Input.dispatchKeyEvent', {type: 'keyDown', key: name, code, windowsVirtualKeyCode: vk, modifiers, text: name === 'Enter' ? String.fromCharCode(13) : undefined});
    await cdp('Input.dispatchKeyEvent', {type: 'keyUp', key: name, code, windowsVirtualKeyCode: vk, modifiers});
  };
  const tabTo = async selector => {
    for (let i = 0; i < 120; i++) {
      await key('Tab', 'Tab', 9);
      const focused = await expr('document.activeElement.matches(' + JSON.stringify(selector) + ')');
      if (focused) {
        assert.ok(await expr('document.activeElement.matches(":focus-visible") && parseFloat(getComputedStyle(document.activeElement).outlineWidth) > 0'));
        return;
      }
    }
    assert.fail('Keyboard could not reach ' + selector);
  };
  const enterTo = async path => {
    const previousLoad = loaded;
    await key('Enter', 'Enter', 13);
    await until(async () => loaded > previousLoad && documentResponse?.url === new URL(path, base).href
      && await expr('document.readyState === "complete"'), path);
    assert.equal(documentResponse.status, 200);
  };
  const checkDimensions = async width => {
    assert.equal(await expr('innerWidth'), width);
    assert.equal(await expr('document.documentElement.scrollWidth'), await expr('document.documentElement.clientWidth'));
  };
  const submit = async (path, fields, destination, keyboard = false) => {
    const start = requests.length;
    const previousLoad = loaded;
    documentResponse = undefined;
    const selector = 'form[action="' + path + '"]';
    await expr('Object.entries(' + JSON.stringify(fields) + ').forEach(([name,value]) => document.querySelector(' +
      JSON.stringify(selector) + ').elements.namedItem(name).value=value)');
    assert.ok(await expr('Boolean(document.querySelector(' + JSON.stringify(selector) + ').elements.namedItem("__RequestVerificationToken")?.value)'));
    if (keyboard) {
      await key('Enter', 'Enter', 13);
    } else {
      await expr('document.querySelector(' + JSON.stringify(selector + ' button[type=submit]') + ').click()');
    }
    await until(async () => loaded > previousLoad && documentResponse?.url === new URL(destination, base).href &&
      await expr('location.href === ' + JSON.stringify(new URL(destination, base).href)), destination);
    assert.equal(documentResponse.status, 200);
    const trace = requests.slice(start);
    assert.ok(trace.some(r => r.method === 'POST' && r.path === path));
    if (destination !== path) assert.ok(trace.some(r => r.redirect === 302 && r.method === 'GET'));
  };
  const exists = selector => expr('Boolean(document.querySelector(' + JSON.stringify(selector) + '))');
  const sql = query => execFileSync('sqlcmd', ['-S',process.env.LESSON08_SQL_SERVER,'-E','-C','-b','-d',process.env.LESSON08_CATALOG,
    '-h','-1','-W','-Q','SET NOCOUNT ON; '+query], {encoding:'utf8'}).trim();
  assert.equal(sql('SELECT DB_NAME()'), process.env.LESSON08_CATALOG);
  const GET = async (path,status=200) => assert.equal(await navigate(path),status,path);
  const main = () => expr('document.querySelector("main").innerText');
  const expect = async value => assert.ok((await main()).includes(value), value);
  const signOut = async () => { if(await exists('form[action="/Account/Logout"]')) await submit('/Account/Logout',{},'/Events'); };
  const signIn = async (email, password) => {
    await signOut(); await GET('/Account/Login');
    await submit('/Account/Login',{Email:email,Password:password},'/Events');
  };
  const ownerEmail = process.env.SeedAccounts__Organizer__Email;
  const adminEmail = process.env.SeedAccounts__Administrator__Email;
  const ownerPassword = process.env.SeedAccounts__Organizer__Password;
  const adminPassword = process.env.SeedAccounts__Administrator__Password;
  const participantPassword = process.env.LESSON08_PARTICIPANT_PASSWORD;

  const request = async (path, fields, token=true) => {
    const result = await expr('fetch('+JSON.stringify(path)+',{method:"POST",body:new URLSearchParams({...'+
      JSON.stringify(fields)+',...('+JSON.stringify(token)+'?{__RequestVerificationToken:document.querySelector("input[name=__RequestVerificationToken]").value}:{})})})'+
      '.then(async response=>({status:response.status,path:new URL(response.url).pathname,query:new URL(response.url).search,redirect:response.redirected,html:await response.text()}))');
    return result;
  };
  const redirect = (result,path,query='') => {
    assert.equal(result.status,200); assert.equal(result.redirect,true); assert.equal(result.path,path);
    if(query) assert.equal(result.query,query);
  };
  const browserRegister = async (label, email) => {
    await signOut(); await GET('/Account/Register');
    await submit('/Account/Register',{DisplayName:label,Email:email,Password:participantPassword,ConfirmPassword:participantPassword},'/Events');
  };
  const idOf = title => Number(sql("SELECT Id FROM dbo.Events WHERE Title=N'"+title+"'"));
  const categoryOf = name => Number(sql("SELECT Id FROM dbo.Categories WHERE Name=N'"+name+"'"));
  const accountId = email => sql("SELECT Id FROM dbo.AspNetUsers WHERE Email=N'"+email+"'");
  const adminRoutes=['/Admin','/Admin/Events','/AdminUsers','/AdminCategories'];
  const account = { a:'first@example.test', b:'second@example.test', other:'other@example.test', dual:'dual@example.test' };
  for(const [name,email] of Object.entries(account)) await browserRegister('Lesson 08 '+name,email);
  const otherId=accountId(account.other), dualId=accountId(account.dual);
  assert.ok(otherId && dualId);
  sql("INSERT dbo.AspNetUserRoles(UserId,RoleId) SELECT u.Id,r.Id FROM dbo.AspNetUsers u CROSS JOIN dbo.AspNetRoles r WHERE (u.Email=N'"+account.other+"' AND r.Name=N'Organizer') OR (u.Email=N'"+account.dual+"' AND r.Name IN (N'Organizer',N'Administrator'));");
  sql("DECLARE @category int=(SELECT Id FROM dbo.Categories WHERE Name=N'Academic'), @owner nvarchar(450)=(SELECT Id FROM dbo.AspNetUsers WHERE Email=N'"+ownerEmail+"'), @other nvarchar(450)=N'"+otherId+"', @now datetime2=DATEADD(day,30,SYSDATETIME()); "+
    "INSERT dbo.Events(Title,Description,Location,StartDateTime,EndDateTime,Capacity,Status,CreatedAt,CategoryId,OrganizerId) VALUES "+
    "(N'Edge Owned',N'Browser fixture',N'Campus',@now,DATEADD(hour,1,@now),4,1,SYSDATETIME(),@category,@owner),"+
    "(N'Edge Foreign',N'Browser fixture',N'Campus',@now,DATEADD(hour,1,@now),4,1,SYSDATETIME(),@category,@other),"+
    "(N'Edge Draft',N'Browser fixture',N'Campus',@now,DATEADD(hour,1,@now),4,0,SYSDATETIME(),@category,@owner),"+
    "(N'Edge Cancelled',N'Browser fixture',N'Campus',@now,DATEADD(hour,1,@now),4,2,SYSDATETIME(),@category,@owner),"+
    "(N'Edge Past',N'Browser fixture',N'Campus',DATEADD(day,-1,SYSDATETIME()),SYSDATETIME(),4,1,SYSDATETIME(),@category,@other); "+
    "DECLARE @i int=1, @missing int=57-(SELECT COUNT(*) FROM dbo.Events); WHILE @i<=@missing BEGIN INSERT dbo.Events(Title,Description,Location,StartDateTime,EndDateTime,Capacity,Status,CreatedAt,CategoryId,OrganizerId) VALUES (CONCAT(N'Edge Paging ',@i),N'Browser fixture',N'Campus',@now,DATEADD(hour,1,@now),4,@i%3,SYSDATETIME(),@category,CASE WHEN @i%2=0 THEN @other ELSE @owner END); SET @i+=1; END;");
  const owned=idOf('Edge Owned'), foreign=idOf('Edge Foreign'), draft=idOf('Edge Draft'), cancelled=idOf('Edge Cancelled'), past=idOf('Edge Past');
  const exact = idOf('Edge Paging 1');
  sql("UPDATE dbo.Events SET Status=1, StartDateTime='"+process.env.LESSON08_FIXED_CLOCK.slice(0,19)+"', EndDateTime=DATEADD(hour,1,CONVERT(datetime2,'"+process.env.LESSON08_FIXED_CLOCK.slice(0,19)+"')) WHERE Id="+exact);
  const baseRow = id => sql('SELECT CONCAT(Status,CHAR(124),OrganizerId,CHAR(124),CategoryId) FROM dbo.Events WHERE Id='+id);
  const regCount = id => Number(sql('SELECT COUNT(*) FROM dbo.Registrations WHERE EventId='+id));
  const eventAndRegistrations = id => sql("SELECT CONVERT(varchar(64),HASHBYTES('SHA2_256',(SELECT * FROM dbo.Events WHERE Id="+id+
    " FOR JSON PATH)+(SELECT * FROM dbo.Registrations WHERE EventId="+id+" ORDER BY Id FOR JSON PATH)),2)");
  const ownedPath = '/Events/Registrations/'+owned, foreignPath='/Events/Registrations/'+foreign;
  for(const path of adminRoutes) {
    const dest='/Account/Login?ReturnUrl='+encodeURIComponent(path);
    await GET(dest);
    const response = await expr('fetch('+JSON.stringify(path)+').then(r=>({status:r.status,path:new URL(r.url).pathname}))');
    assert.deepEqual(response,{status:200,path:'/Account/Login'});
  }
  await signIn(account.a,participantPassword);
  for(const path of adminRoutes) {
    const response = await expr('fetch('+JSON.stringify(path)+').then(r=>({status:r.status,path:new URL(r.url).pathname}))');
    assert.deepEqual(response,{status:403,path:'/Account/AccessDenied'});
  }
  await GET('/Events/Details/'+owned);
  redirect(await request('/Registrations/Register/'+owned,{}),'/Events/Details/'+owned);
  await GET('/Registrations/Mine'); await expect('Edge Owned'); assert.equal(regCount(owned),1);
  redirect(await request('/Registrations/Cancel/'+Number(sql('SELECT Id FROM dbo.Registrations WHERE EventId='+owned)),{}),'/Registrations/Mine');
  assert.equal(regCount(owned),0);
  await GET('/Events/Details/'+owned); redirect(await request('/Registrations/Register/'+owned,{}),'/Events/Details/'+owned);
  await signIn(account.b,participantPassword);
  await GET('/Events/Details/'+owned); redirect(await request('/Registrations/Register/'+owned,{}),'/Events/Details/'+owned);
  for(const email of [account.a,account.b]) {
    sql("INSERT dbo.Registrations(UserId,EventId,CreatedAt) SELECT Id,"+foreign+",SYSDATETIME() FROM dbo.AspNetUsers WHERE Email=N'"+email+"';");
  }
  await signIn(ownerEmail,ownerPassword);
  for(const path of adminRoutes) {
    const status = await expr('fetch('+JSON.stringify(path)+').then(r=>r.status)');
    assert.equal(status,403);
  }
  await GET('/Events/Manage');
  for(const id of [owned,draft,cancelled]) assert.ok(await exists('main a[href="/Events/Registrations/'+id+'"]'));
  assert.equal(await exists('main a[href="'+foreignPath+'"]'),false);
  await clickNavigate('main a[href="'+ownedPath+'"]',new URL(ownedPath,base).href);
  for(const value of ['Edge Owned','Lesson 08 a','Lesson 08 b',account.a,account.b,'Current registrations\n2','Remaining capacity\n2']) await expect(value);
  assert.equal(regCount(owned),2);
  const beforeForeign = eventAndRegistrations(foreign);
  const deniedRegistration = async (path, status) => {
    const response = await expr("fetch("+JSON.stringify(path)+").then(async r=>({status:r.status,body:await r.text()}))");
    assert.equal(response.status,status);
    for(const value of ['Edge Foreign','Lesson 08 a','Lesson 08 b',account.a,account.b]) {
      assert.equal(response.body.includes(value),false);
    }
    return response.body;
  };
  assert.equal(await deniedRegistration(foreignPath,404),
    await deniedRegistration('/Events/Registrations/2147483647',404));
  assert.equal(eventAndRegistrations(foreign),beforeForeign);
  console.log('Owned/foreign/missing registrations and login/403 boundaries: owned='+owned+' foreign='+foreign+' SQL counts=2/2; Participant Register/Mine/Cancel passed');
  await signIn(account.dual,participantPassword);
  await GET(foreignPath); for(const value of ['Back to Administrator Event Oversight',account.a,account.b,'Remaining capacity\n2']) await expect(value);
  const visitedLinks = new Set();
  for(const pageNumber of [1,2]) {
    await GET('/Admin/Events?page='+pageNumber+'&pageSize=50');
    const cards = await expr(`Array.from(document.querySelectorAll("main article")).map(card => ({
      title: card.querySelector("h2").innerText,
      text: card.innerText,
      links: Array.from(card.querySelectorAll('a[href^="/Events/Registrations/"]'), link => link.getAttribute("href"))
    }))`);
    assert.equal(cards.length,pageNumber===1 ? 50 : 7);
    for(const card of cards) {
      assert.equal(card.links.length,1);
      const [path] = card.links;
      assert.equal(visitedLinks.has(path),false);
      visitedLinks.add(path);
      const status = await expr(`fetch(${JSON.stringify(path)}).then(async response => ({
        code: response.status,
        heading: new DOMParser().parseFromString(await response.text(), "text/html").querySelector("main h1")?.textContent
      }))`);
      assert.deepEqual(status,{code:200,heading:'Registrations for '+card.title});
      if(path===foreignPath) assert.ok(card.text.includes('Current registrations\n'+regCount(foreign)));
    }
  }
  assert.equal(visitedLinks.size,57);
  await viewport(320,780,true);
  await GET('/Admin/Events?pageSize=50');
  await checkDimensions(320);
  await tabTo('main a[href="'+foreignPath+'"]');
  await enterTo(foreignPath);
  await checkDimensions(320);
  await tabTo('main a[href="/Admin/Events"]');
  await enterTo('/Admin/Events');
  await viewport(1366,820);
  console.log('Dual-role Edge: one allowed registration link per card across both pages (57/57); foreign link and return activated by keyboard at 320px');
  await signIn(adminEmail,adminPassword);
  await GET('/Admin');
  for(const label of ['Event Oversight','Organizer Access','Categories']) await expect(label);
  for(const size of [10,25,50]) {
    await GET('/Admin/Events?pageSize='+size); await expect('Showing 1–'+size+' of 57 Events.');
    assert.equal(await expr('document.querySelectorAll("main article").length'),size);
    assert.equal(await exists('main a[href^="/Events/Registrations/"]'),false);
    await GET('/Admin/Events?page=999&pageSize='+size);
    await expect('Showing '+(Math.floor(56/size)*size+1)+'–57 of 57 Events.');
  }
  await GET('/Admin/Events?pageSize=3',400); await expect('Invalid page size');
  await deniedRegistration(foreignPath,403);
  assert.equal(eventAndRegistrations(foreign),beforeForeign);
  const page='/Admin/Events?page=2&pageSize=25';
  await GET(page);
  const action=await expr('new URL(document.querySelector("main form[action^=\\"/Admin/CancelEvent/\\"]").action).pathname');
  const candidate=Number(action.split('/').pop());
  let before=baseRow(candidate); assert.ok(before.startsWith('1|'));
  const missingToken=await request(action,{},false); assert.equal(missingToken.status,400); assert.equal(baseRow(candidate),before);
  const cancel=await request(action+'?page=2&pageSize=25',{}); redirect(cancel,'/Admin/Events','?page=2&pageSize=25');
  assert.ok(cancel.html.includes('was cancelled by an Administrator')); assert.equal(baseRow(candidate),'2'+before.slice(1));
  for(const id of [draft,cancelled,past,exact]) {
    before=baseRow(id);
    const refused=await request('/Admin/CancelEvent/'+id,{});
    redirect(refused,'/Admin/Events');
    assert.ok(refused.html.includes([past,exact].includes(id)?'only before it starts':'Only a Published Event'));
    assert.equal(baseRow(id),before);
  }
  console.log('Administrator Edge pagination: 57 rows, sizes 10/25/50, 400 invalid size; cancellation id='+candidate+' retained page=2&pageSize=25 and owner; no-token=400; Draft='+draft+' Cancelled='+cancelled+' Past='+past+' Exact='+exact+' unchanged');
  await GET('/AdminUsers');
  const memberId=accountId(account.a);
  const grant='/AdminUsers/GrantOrganizer/'+memberId, remove='/AdminUsers/RemoveOrganizer/'+memberId;
  redirect(await request(grant,{}),'/AdminUsers');
  sql("UPDATE dbo.Events SET OrganizerId=N'"+memberId+"' WHERE Id="+draft+";");
  const promotedOwner=baseRow(draft);
  await signIn(account.a,participantPassword); await GET('/Events/Manage'); await expect('Edge Draft');
  await signIn(adminEmail,adminPassword); await GET('/AdminUsers'); redirect(await request(remove,{}),'/AdminUsers');
  await signIn(account.a,participantPassword);
  assert.equal(await expr('fetch("/Events/Manage").then(r=>r.status)'),403);
  assert.equal(baseRow(draft),promotedOwner);
  console.log('Organizer membership: grant and removal reflected in fresh Edge sessions; draft '+draft+' retained owner after removal');
  await signIn(adminEmail,adminPassword);
  await GET('/AdminCategories/Create'); const catCount=()=>Number(sql('SELECT COUNT(*) FROM dbo.Categories'));
  let categoryCount=catCount();
  for(const value of ['  ','x'.repeat(101)]) {
    const invalid=await request('/AdminCategories/Create',{Name:value});
    assert.equal(invalid.status,200); assert.equal(invalid.redirect,false);
    assert.ok(invalid.html.includes('field-validation-error'));
    assert.equal(catCount(),categoryCount);
  }
  redirect(await request('/AdminCategories/Create',{Name:'  Technology  '}),'/AdminCategories');
  const technology=categoryOf('Technology'); assert.ok(technology>0);
  const duplicate=await request('/AdminCategories/Create',{Name:'technology'});
  assert.equal(duplicate.redirect,false); assert.ok(duplicate.html.includes('already exists'));
  redirect(await request('/AdminCategories/Create',{Name:'Arts'}),'/AdminCategories');
  const edit='/AdminCategories/Edit/'+technology; await GET(edit);
  const conflict=await request(edit,{Name:'ARTS'}); assert.ok(conflict.html.includes('already exists'));
  redirect(await request(edit,{Name:'Technology'}),'/AdminCategories');
  const referenced=categoryOf('Academic'), eventState=eventAndRegistrations(owned);
  await GET('/AdminCategories/Delete/'+referenced); await expect('currently used');
  assert.equal(await exists('main button[type=submit]'),false);
  assert.equal(eventAndRegistrations(owned),eventState);
  assert.equal(categoryOf('Academic'),referenced);
  const refused=await request('/AdminCategories/DeleteConfirmed/'+referenced,{});
  redirect(refused,'/AdminCategories'); assert.ok(refused.html.includes('in use and cannot be deleted'));
  assert.equal(eventAndRegistrations(owned),eventState); assert.equal(categoryOf('Academic'),referenced);
  await GET('/AdminCategories/Delete/'+technology); await expect('Permanently Delete Category'); assert.equal(categoryOf('Technology'),technology);
  assert.equal(eventAndRegistrations(owned),eventState);
  await submit('/AdminCategories/DeleteConfirmed/'+technology,{},'/AdminCategories');
  assert.equal(categoryOf('Technology'),0); assert.equal(eventAndRegistrations(owned),eventState);
  console.log('Category forms: spaces/101 unchanged, trimmed Technology id='+technology+', duplicate/create/edit refusal, unchanged edit accepted, unused deletion; referenced id='+referenced+' and Event '+owned+' unchanged');
  await viewport(320,780,true); await GET('/Admin/Events');
  await checkDimensions(320);
  await tabTo('#adminPageSize');
  await tabTo('main form[method=get] button');
  const arts = categoryOf('Arts');
  for(const path of ['/AdminCategories/Create','/AdminCategories/Edit/'+arts]) {
    const categoryTotal = catCount();
    await GET(path);
    await checkDimensions(320);
    assert.ok(await exists('label[for=Name]'));
    await tabTo('#Name');
    await expr('document.activeElement.select()');
    await cdp('Input.insertText',{text:'Academic'});
    await tabTo('main form button[type=submit]');
    await enterTo(path);
    await checkDimensions(320);
    await expect('A Category with this name already exists.');
    assert.equal(await expr('document.querySelector("#Name").value'),'Academic');
    assert.equal(await expr('document.getElementById(document.querySelector("#Name").getAttribute("aria-describedby")).innerText'),
      'A Category with this name already exists.');
    assert.equal(catCount(),categoryTotal);
    assert.equal(categoryOf('Arts'),arts);
    await tabTo('#Name');
  }
  await GET('/AdminCategories/Delete/'+referenced); await checkDimensions(320);
  assert.ok(await exists('main [role=alert]'));
  await tabTo('main a[href="/AdminCategories"]');
  assert.equal(await expr('document.activeElement.innerText.trim()'),'Keep Category');
  await enterTo('/AdminCategories');
  assert.equal(categoryOf('Academic'),referenced);
  console.log('Keyboard at 320px: page-size controls, Create and Edit linked field errors, and Keep Category; SQL rows unchanged');
  await GET('/Home/Privacy'); await expect('An Administrator-only account cannot access');
  await viewport(1366,820);
  await signOut();
  for(const size of [10,25,50]) { await GET('/Events?search=Edge&categoryId='+referenced+'&pageSize='+size); await expect('Showing'); }
  await GET('/Events/Details/'+cancelled); await expect('Cancelled');
  await signIn(ownerEmail,ownerPassword);
  await GET('/Events/Create');
  const newCategory=String(referenced);
  const future=sql("SELECT CONVERT(varchar(16),DATEADD(day,45,SYSDATETIME()),126)");
  const futureEnd=sql("SELECT CONVERT(varchar(16),DATEADD(hour,1,DATEADD(day,45,SYSDATETIME())),126)");
  redirect(await request('/Events/Create',{Title:'Edge Lifecycle',Description:'Fixture',Location:'Campus',StartDateTime:future,EndDateTime:futureEnd,Capacity:'4',CategoryId:newCategory}),'/Events/Manage');
  const lifecycle=idOf('Edge Lifecycle'); assert.ok(lifecycle>0); assert.equal(sql('SELECT CONVERT(varchar(19),CreatedAt,126) FROM dbo.Events WHERE Id='+lifecycle),process.env.LESSON08_FIXED_CLOCK.slice(0,19));
  await GET('/Events/Edit/'+lifecycle);
  redirect(await request('/Events/Edit/'+lifecycle,{Title:'Edge Lifecycle',Description:'Fixture',Location:'Updated Campus',StartDateTime:future,EndDateTime:futureEnd,Capacity:'5',CategoryId:newCategory}),'/Events/Manage');
  await GET('/Events/Manage'); redirect(await request('/Events/Publish/'+lifecycle,{}),'/Events/Manage'); assert.ok(baseRow(lifecycle).startsWith('1|'));
  redirect(await request('/Events/Cancel/'+lifecycle,{}),'/Events/Manage'); assert.ok(baseRow(lifecycle).startsWith('2|'));
  redirect(await request('/Events/Create',{Title:'Edge Deletable',Description:'Fixture',Location:'Campus',StartDateTime:future,EndDateTime:futureEnd,Capacity:'4',CategoryId:newCategory}),'/Events/Manage');
  const deletable=idOf('Edge Deletable'); await GET('/Events/Delete/'+deletable); assert.equal(idOf('Edge Deletable'),deletable);
  const deleteAction=await expr('new URL(document.querySelector("main .confirmation-panel form, main form[action^=\\"/Events/Delete\\"]").action).pathname');
  redirect(await request(deleteAction,{}),'/Events/Manage'); assert.equal(idOf('Edge Deletable'),0);
  console.log('Edge regression: catalog search/category and 10/25/50, Cancelled Details, Organizer Create/Edit/Publish/Cancel/Delete id='+lifecycle+'/'+deletable+'; narrow 320px layout, label, keyboard focus and Privacy verified');

  const evidenceDir = process.env.CEMS_A11Y_EVIDENCE;
  if (evidenceDir) {
    await mkdir(evidenceDir, { recursive: true });
    const browserName = version.Browser.split('/')[0];
    for (const [actor, email, password, destination, pages] of [
      ['visitor', null, null, '/Account/Login', ['/Account/Register', '/Events']],
      ['participant', account.a, participantPassword, '/Registrations/Mine', ['/Participant', '/Events/Details/'+owned]],
      ['organizer', ownerEmail, ownerPassword, '/Events/Manage', ['/Events/Create', '/Events/Registrations/'+owned]],
      ['administrator', adminEmail, adminPassword, '/Admin', ['/Admin/Events', '/AdminCategories/Create', '/AdminUsers']]
    ]) {
      if (email) await signIn(email, password); else await signOut();
      for (const [width, height] of [[320,780], [1366,820]]) {
        await viewport(width,height,width === 320);
        await GET('/Events');
        await checkDimensions(width);
        const link = 'nav a[href="'+destination+'"]';
        if (width === 320) {
          await tabTo('.menu-toggle');
          await key(' ', 'Space', 32);
          assert.equal(await expr('document.querySelector(".menu-toggle").getAttribute("aria-expanded")'), 'true');
        } else {
          await tabTo('main form button[type=submit]');
          const prior = loaded;
          await key(' ', 'Space',32);
          await until(() => loaded > prior && documentResponse?.status === 200, 'Space activates catalog filters');
        }
        await tabTo(link);
        await key('Tab','Tab',9,8);
        assert.equal(await expr('document.activeElement.matches('+JSON.stringify(link)+')'),false);
        await key('Tab','Tab',9);
        assert.ok(await expr('document.activeElement.matches('+JSON.stringify(link)+') && document.activeElement.matches(":focus-visible") && parseFloat(getComputedStyle(document.activeElement).outlineWidth)>0'));
        await enterTo(destination);
        for (const path of [destination, ...pages]) {
          if (path !== destination) await GET(path);
          await checkDimensions(width);
          assert.ok(await expr('document.querySelector("main h1")?.textContent.trim().length > 0'));
        }
        // Capture approved synthetic pages with no credentials, roster, or account table.
        await GET(destination);
        const captured = await cdp('Page.captureScreenshot', {format:'png'});
        await writeFile(join(evidenceDir, browserName+'-'+actor+'-'+width+'.png'), Buffer.from(captured.data,'base64'));
        console.log('Accessibility matrix: '+browserName+' '+actor+' '+width+'x'+height+
          ' Tab, Shift+Tab, Enter, Space, visible focus, heading, no horizontal overflow; '+[destination,...pages].join(', '));
      }
    }
  }
} finally {
  ws?.close();
  browser.kill();
}
