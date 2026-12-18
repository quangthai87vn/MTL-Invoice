const {chromium}=require("/srv/.playwright/package");
const assert=require("node:assert/strict"),fs=require("node:fs");
const {browserLogin,otp}=require("./session.cjs");
const {A,B,ha}=JSON.parse(fs.readFileSync("/tmp/p1-state"));
const aid=A.split("/").pop(),bid=B.split("/").pop();
const action=name=>'[data-act="'+name+'"]';
async function companies(page){
  await page.waitForSelector("#shell");
  if(page.viewportSize().width<=1020)await page.click("header "+action("menu"));
  await page.click(action("nav:companies"));
  await page.waitForSelector("#list .companies tbody tr");
}
async function width(page,w){
  await page.setViewportSize({width:w,height:800});
  assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),"overflow "+w);
  assert(await page.evaluate(()=>Array.from(document.querySelectorAll("#top button")).every(el=>{
    const rect=el.getBoundingClientRect();
    return rect.top>=0 && rect.bottom<=document.querySelector("#top").getBoundingClientRect().bottom;
  })),"account overlaps header "+w);
}
async function choose(page,id){
  await page.click("header .company");
  await page.click("#box "+action("choose:"+id));
  await page.waitForSelector("#list tbody tr");
}
(async()=>{
 const b=await chromium.launch({chromiumSandbox:true});
 const errors=[],privateCalls=[];
 try{
  fs.mkdirSync("/tmp/screens",{recursive:true});
  const p=await b.newPage({viewport:{width:1366,height:800}});
  p.on("pageerror",e=>errors.push(e.message));p.setDefaultTimeout(6500);
  await p.goto("http://localhost:8080/");await p.waitForSelector("#login");
  await p.screenshot({path:"/tmp/screens/signin.png"});
  const proof=()=>p.fill("#box [name=confirmCode]",otp(fs.readFileSync("/data/fixture-mfa","utf8")));
  await browserLogin(p);
  await companies(p);
  await p.waitForSelector("#list tbody tr");await p.waitForSelector("#legacy");
  await choose(p,aid);
  await p.screenshot({path:"/tmp/screens/companies.png"});
  await p.click(action("new"));await p.waitForSelector("#box input[name=taxId]");
  await p.keyboard.press("Escape");await p.waitForSelector("#box",{state:"hidden"});
  await p.click(action("staff:"+aid));await p.waitForSelector(action("grant:"+ha));
  await p.click(action("invite"));await p.fill("#box [name=email]","pending@example.org");
  await proof();await p.click("#box [type=submit]");await p.waitForSelector("#box input[readonly]");assert.equal(await p.locator("#invitation").count(),0);
  await p.keyboard.press("Escape");
  await p.click(action("nav:invitations"));await p.waitForSelector("#list tbody tr");
  await p.click(action("theme"));await p.click("[data-act^='cancel:']");
  await p.click("#box [type=submit]");await p.waitForSelector("#list .empty");
  await p.click(action("theme"));
  for(const section of ["roles","accounts","log"]){
    await p.click(action("nav:"+section));await p.waitForSelector("#list tbody tr");
    await width(p,768);await width(p,320);await width(p,1366);
  }
  // A delayed membership response must not repaint after switching to B.
  let proceed,started;
  const held=new Promise(ok=>proceed=ok),waiting=new Promise(ok=>started=ok);
  await p.route("**/api/"+A+"/members?*",async route=>{
    const response=await route.fetch();started();await held;
    await route.fulfill({response}).catch(()=>{});
  },{times:1});
  await companies(p);await p.click(action("staff:"+aid));await waiting;
  await choose(p,bid);proceed();
  await p.click(action("staff:"+bid));await p.waitForSelector("#list tbody tr");
  assert(!await p.locator("#list").getByText("admin@example.org").count());
  assert.match(await p.innerText(".company"),/An Phát/);
  const ctx=await b.newContext({viewport:{width:390,height:844}});
  ctx.setDefaultTimeout(6500);
  ctx.on("request",r=>{if(r.url().includes("/api/")&&!r.url().includes("/api/v2/"))privateCalls.push(r.url())});
  ctx.on("page",page=>page.on("pageerror",e=>errors.push(e.message)));
  const one=await ctx.newPage();
  await browserLogin(one,"ha@example.org",null);
  await companies(one);
  await choose(one,aid);
  assert.equal(await one.locator("#legacy").count(),0);
  assert.match(await one.innerText(".company"),/MTL Technology/);
  await one.screenshot({path:"/tmp/screens/mobile.png"});
  await one.click(action("theme"));
  await width(one,320);
  await one.screenshot({path:"/tmp/screens/dark.png"});
  const two=await ctx.newPage();
  await two.goto("http://localhost:8080/");await companies(two);
  assert.match(await two.innerText(".company"),/MTL Technology/);
  await choose(p,aid);await p.click(action("staff:"+aid));
  await p.click(action("grant:"+ha));await p.click(action("remove:"+ha));
  assert.match(await p.innerText("#box"),/ha@example.org.*MTL Technology/);await proof();
  await p.click("#box [type=submit]");await p.waitForSelector("#box",{state:"hidden"});
  for(const page of [one,two]){
    const status=await page.evaluate(async path=>(await fetch("/api/"+path)).status,A);
    assert.equal(status,401);
    await page.evaluate(()=>document.dispatchEvent(new Event("visibilitychange")));
    await page.waitForSelector("#login");
    assert.equal(await page.locator("#content").innerText(),"");
  }
  await browserLogin(one,"ha@example.org",null);
  await companies(one);
  assert(!await one.locator("#list").getByText(/MTL Technology/).count());
  assert.match(await one.innerText("#list"),/Chỉ xem/);
  assert.deepEqual(privateCalls,[]);
  assert.deepEqual(errors,[]);
  await p.click(action("logout"));await p.waitForSelector("#password");
  console.log("PASS P1.10 two browser tabs, immediate revocation, preserved B, delayed A, no legacy requests, 320-1366px and themes");
 }finally{await b.close()}
})().catch(e=>{console.error(e.stack);process.exitCode=1});
