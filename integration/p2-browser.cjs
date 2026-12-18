const {chromium}=require("/srv/.playwright/package"),assert=require("node:assert/strict"),fs=require("node:fs");
const {browserLogin}=require("./session.cjs");
(async()=>{
 const b=await chromium.launch({chromiumSandbox:true});
 try{
   fs.mkdirSync("/tmp/screens",{recursive:true});
   const p=await b.newPage({viewport:{width:1366,height:850}}),errors=[];
   p.on("pageerror",e=>errors.push(e.message));
   p.setDefaultTimeout(9000);
   const click=act=>p.click('[data-act="'+act+'"]');
   async function resize(width){
     await p.setViewportSize({width,height:850});
     assert(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth &&
       (!document.querySelector("dialog").open || document.querySelector("dialog").scrollWidth<=document.querySelector("dialog").clientWidth+1)),"overflow "+width);
   }
   const shot=name=>p.screenshot({path:"/tmp/screens/"+name+".png"});
   await browserLogin(p);
   await click("nav:mailboxes");
   await p.waitForSelector("#list tbody tr");
   await shot("mailboxes");
   await p.locator("tbody tr").filter({hasText:"new@example.org"}).getByText("Quản lý").click();
   await p.getByText("Thử IMAP").click();
   await p.getByText("Kết nối thành công.").waitFor();
   await shot("schedule");
   await resize(320);await resize(1366);
   await p.selectOption("#box select[name=mode]","manual");
   await p.click("#box [type=submit]");
   await p.waitForSelector("#box",{state:"hidden"});
   await p.locator("tbody tr").filter({hasText:"new@example.org"}).getByText("Quản lý").click();
   await p.getByText("Đổi kết nối").click();
   assert.equal(await p.inputValue("#box [name=password]"),"");
   await p.fill("#box [name=password]","fixture-mail-secret");
   await p.click("#box [type=submit]");
   await p.waitForSelector("#box [name=taxId]");
   await p.keyboard.press("Escape");
   for(const name of ["runs","quarantine","history","mailboxes"]){
     await click("nav:"+name);await p.waitForSelector("#list tbody tr");
     await shot(name);
     if(name==="history"){
       await p.locator("tbody tr").filter({hasText:"alpha@example.org"}).getByText("Xem trước").click();
       await p.waitForSelector("#box[open]");assert.match(await p.innerText("#box"),/Đã nhập từ nguồn/);
       await shot("preview");await resize(320);await p.keyboard.press("Escape");
     }
     for(const w of [320,390,768,1024,1366]){await resize(w);if(w===390&&name==="mailboxes")await shot("mobile")}
   }
   await click("theme");await shot("dark");
   assert.deepEqual(errors,[]);
   const user=await b.newPage();
   await browserLogin(user,"viewer@example.org",null);
   assert.equal(await user.locator('[data-act="nav:mailboxes"],[data-act="nav:quarantine"],[data-act="nav:history"]').count(),0);
   console.log("PASS P2 Chromium IMAP test, scheduling, no returned password, import preview, quarantine, desktop/mobile and hidden admin actions");
 }finally{await b.close()}
})().catch(e=>{console.error(e.stack);process.exitCode=1});
