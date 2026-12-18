const {chromium}=require("/srv/.playwright/package"),assert=require("node:assert/strict"),fs=require("node:fs");
const {browserLogin}=require("./session.cjs");
const {A,B}=JSON.parse(fs.readFileSync("/data/p2.json"));
const select=name=>'[data-act="'+name+'"]';
(async()=>{
 const b=await chromium.launch({chromiumSandbox:true});
 const errors=[];
 try{
   fs.mkdirSync("/tmp/screens",{recursive:true});
   const p=await b.newPage({viewport:{width:1366,height:880},acceptDownloads:true});
   p.on("pageerror",e=>{errors.push(e.message);console.error("Browser error",e.message)});
   p.setDefaultTimeout(8000);
   const shot=name=>p.screenshot({path:"/tmp/screens/"+name+".png"});
   const click=name=>p.click(select(name));
   const drawer=()=>p.waitForSelector("#box.drawer[open]");
   const idle=()=>p.waitForSelector("#list:not([aria-busy]) tbody tr");
   const close=async()=>{await p.keyboard.press("Escape");await p.waitForSelector("#box",{state:"hidden"})};
   const resize=async width=>{
     await p.setViewportSize({width,height:880});
     assert(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth&&
       [...document.querySelectorAll("dialog[open],#list,.metric")].every(e=>e.scrollWidth<=e.clientWidth+1)),"overflow "+width);
   };
   await browserLogin(p,"accountant@example.org",null);
   await idle();
   if(!((await p.innerText("#context")).includes("0000000001"))){
     await click("choose");await click("choose:"+A);await idle();
   }
   assert.equal(await p.locator(select("book:scan")).count(),0);
   assert.match(await p.innerText("#metrics"),/407\.065\.600/);
   await click("book:filters");await p.fill("[name=seller]","không áp dụng");await close();
   assert.match(await p.innerText("#metrics"),/407\.065\.600/);
   await click("book:filters");await p.fill("#box [name=from]","2026-10-01");await shot("filters");
   await p.click("#box [type=submit]");
   await p.locator("#metrics").getByText(/368\.334\.400/).waitFor();
   await click("book:page:2");
   await p.locator(".pages").getByText(/21–40/).waitFor();
   await p.evaluate(()=>window.scrollTo(0,0));
   await shot("invoices");
   const item=p.locator("#list button.link[data-act^='book:detail']").first();
   await item.focus();await p.keyboard.press("Enter");await drawer();
   await shot("detail");
   const xml=p.waitForEvent("download");
   await p.click('#box [data-act^="book:xml"]');
   assert((await xml).suggestedFilename().endsWith(".xml"));
   await resize(320);await shot("detail-mobile");await close();await resize(1366);
   assert.match(await p.innerText(".pages"),/21–40/);
   async function save(key){
     await click("book:export");await p.waitForSelector("#estimate strong");
     if(key==="demo")await shot("export");
     const pending=p.waitForEvent("download");
     await p.click("#box [type=submit]");const file=await pending;
     await file.saveAs("/tmp/p3/browser-"+key+".xlsx");
     await p.waitForSelector("#box",{state:"hidden"});
   }
   await save("demo");
   await click("book:tab:Supplement");
   await p.locator("#metrics").getByText(/95\.150\.800/).waitFor();
   await save("subset");
   await p.evaluate(()=>window.scrollTo(0,0));
   await click("theme");await shot("dark");
   for(const w of [1024,768,390,320,1366]){await resize(w);if(w===390)await shot("mobile")}
   await click("theme");
   await click("book:clear");await idle();
   await item.click();await drawer();
   await p.fill("[name=note]","Đã nhận chứng từ");
   await p.click("#box [type=submit]");await p.waitForSelector("#box",{state:"hidden"});await idle();
   await item.click();await drawer();
   assert.match(await p.innerText("#box"),/Đã nhận chứng từ/);await close();
   await click("nav:tasks");await idle();await shot("tasks");
   await p.locator('#list [data-act^="book:detail"]').first().click();await drawer();
   await p.selectOption("#box [name=status]","Closed");await p.click("#box [type=submit]");
   await p.waitForSelector("#box .error:not([hidden])");await close();
   await click("nav:invoices");await idle();
   let release,started;
   const gate=new Promise(ok=>release=ok),waiting=new Promise(ok=>started=ok);
   await p.route("**/companies/"+A+"/invoices?*q=*",async route=>{
     const response=await route.fetch();started();await gate;await route.fulfill({response}).catch(()=>{});
   },{times:1});
   await p.fill("#query","nguoi ban");
   await Promise.race([waiting,new Promise((_,fail)=>setTimeout(()=>fail(Error("response not held")),6000))]);
   await click("choose");await click("choose:"+B);await idle();release();
   assert.match(await p.innerText("#list"),/Chỉ B/);assert.equal(await p.inputValue("#query"),"");
   assert.equal(await p.locator(select("book:export")).count(),0);
   await item.click();await drawer();
   assert.equal(await p.locator("#box [type=submit],#box textarea,#box [data-act^='book:xml']").count(),0);
   assert(!/TestPrivateNote|Người bán/.test(await p.innerText("#content")));
   assert.deepEqual(errors,[]);
   console.log("PASS Chromium page 2, all filtered workbooks, XML, notes, close reason, keyboard, roles, delayed company switch, 320–1366px");
 }finally{await b.close()}
})().catch(e=>{console.error(e.stack);process.exitCode=1});
