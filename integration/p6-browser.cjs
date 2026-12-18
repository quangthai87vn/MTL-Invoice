const {chromium}=require("/srv/.playwright/package");
const fs=require("node:fs"),assert=require("node:assert/strict");
const {browserLogin}=require("./session.cjs");
const k=JSON.parse(fs.readFileSync("/data/p6-fixture.json","utf8"));
const selector=action=>'[data-act="'+action+'"]';
const click=(p,id)=>p.locator(selector(id)).first().click();
const close=async p=>{await p.keyboard.press("Escape");await p.locator("#box").waitFor({state:"hidden"})};
const shot=(p,name)=>p.screenshot({path:"/tmp/screens/"+name+".png"});
const sizes=[320,390,768,1024,1366,1440];
const check=async(p,width,label)=>{
  await p.setViewportSize({width,height:900});
  await p.waitForTimeout(80);
  const overflow=await p.evaluate(()=>[document.documentElement,...document.querySelectorAll("#list,#content,#top,#userTabs,dialog[open],.setup")].filter(e=>e.scrollWidth>e.clientWidth+2).map(e=>[e.id,e.scrollWidth,e.clientWidth]));
  assert(!overflow.length,label+" overflow "+width+" "+JSON.stringify(overflow));
};
const nav=async(p,id)=>{
  await p.setViewportSize({width:1440,height:900});
  await click(p,"nav:"+id);
  await p.waitForSelector("#list tbody tr, #content .invoiceRow, #content .bills tbody tr, #content .empty h2",{timeout:6000});
};
async function wizard(p){
  await nav(p,"companies");
  const fill=(key,value)=>p.fill('#box [name="'+key+'"]',value);
  const submit=()=>p.click('#box [type="submit"]');
  const proof=()=>fill("confirmCode",require("./session.cjs").otp(k.a));
  const mst="0000000088";
  assert.equal(await p.locator("#list").getByText(mst,{exact:false}).count(),0);
  await click(p,"new");
  await fill("name","Doanh nghiệp thử nghiệm");await fill("shortName","Đơn vị thử");
  await fill("taxId",mst);await fill("proposedEmail","new@example.org");await submit();
  await fill("host","imap.test");await shot(p,"wizard-mailbox");
  await fill("password","fixture-mail-secret");await submit();
  await fill("taxId",mst);await submit();
  await p.waitForSelector("#content .setup");
  await p.waitForSelector("#list .empty");await shot(p,"wizard-staff");
  await click(p,"invite");await fill("email","onboard@example.org");await proof();await submit();
  await p.waitForSelector("#box input[readonly]");await close(p);
  await nav(p,"accounts");await nav(p,"offers");await p.getByText("onboard@example.org").waitFor();
  await nav(p,"accounts");
  await click(p,"p6:new");await fill("name","Quản lý mới");await fill("email","new-manager@example.org");
  await p.selectOption('#box [name="role"]',"Admin");await proof();await submit();
  await p.waitForSelector("#box input[readonly]");await close(p);await nav(p,"offers");
  await p.getByText("new-manager@example.org").waitFor();
  console.log("PASS wizard company, IMAP, MST confirmation, staff and system invitations through UI");
}
async function main(){
  const browser=await chromium.launch({chromiumSandbox:true});
  const errors=[];let menu;
  try{
    for(const id of ["a","root","staff","viewer"]){
      const p=await browser.newPage({viewport:{width:1440,height:900}});
      p.setDefaultTimeout(7000);
      p.on("pageerror",e=>{errors.push(e.message);console.error(e.message)});
      p.on("response",res=>{if(res.status()>=400&&!(res.url().endsWith("/me")&&res.status()===401))errors.push(res.status()+" "+res.url().split("?")[0])});
      if(id==="root")await browserLogin(p);
      else await browserLogin(p,id+"@example.org",k[id]||null);
      const links=await p.locator("#side nav button,#side nav a").allTextContents();
      if(id==="staff"||id==="viewer"){
        assert.equal(await p.locator(selector("nav:accounts")).count(),0);
        assert.equal(await p.locator(selector("nav:mailboxes")).count(),0);
        await p.waitForSelector("#content table tbody tr");
        await check(p,390,id);await shot(p,id+"-390");await p.close();continue;
      }
      if(menu)assert.deepEqual(links,menu);else menu=links;
      for(const page of ["accounts","companies","mailboxes","roles","log","invoices"]){
        await nav(p,page);
        const label=id+"-"+page;console.log("view",label);
        for(const theme of ["light","dark"]){
          if(theme==="dark")await click(p,"theme");
          for(const width of sizes){
            await check(p,width,label);
            assert.equal((await p.locator("#top .company span").textContent())==="Toàn hệ thống",page!=="invoices");
            if([390,1440].includes(width))await shot(p,label+"-"+theme+"-"+width);
          }
          if(theme==="dark")await click(p,"theme");
        }
        if(page==="accounts"){
          if(id==="a"){
            await p.getByRole("button",{name:"Được bảo vệ"}).first().click();
            assert.equal(await p.locator('#box [data-act^="p6:change:"]').count(),0);
            await shot(p,"protected");await p.locator('#box [data-act^="p6:audit:"]').click();
            await p.waitForSelector("#auditCriteria span");await nav(p,page);
          }
          await click(p,"p6:tab:staff");await p.waitForSelector("table.accounts tbody tr");
          await p.fill("#q","staff@");await p.waitForFunction(()=>document.querySelectorAll("table.accounts tbody tr").length===1);
          await p.locator('table.accounts [data-act^="p6:view:"]').first().click();
          await p.waitForSelector("#box");await shot(p,id+"-drawer");
          for(const size of sizes)await check(p,size,"drawer");await close(p);
          await click(p,"p6:new");await p.selectOption('#box [name="role"]',"Admin");
          assert(await p.locator("#allAccess").isVisible());await check(p,320,"invitation");await close(p);
        }
        if(page==="companies"){
          await click(p,"new");await p.waitForSelector(".setup");await shot(p,"wizard");
          for(const size of sizes)await check(p,size,"wizard");await close(p);
        }
      }
      await p.close();
    }
    const setup=await browser.newPage({viewport:{width:1440,height:900}});
    setup.setDefaultTimeout(10000);
    setup.on("pageerror",e=>errors.push(e.message));
    await browserLogin(setup,"a@example.org",k.a);await wizard(setup);await setup.close();
    assert.deepEqual(errors,[]);
    console.log("PASS 13/15 same menus, protected account, drawer, six views x two admins x two themes x six widths, staff navigation");
  }finally{await browser.close()}
}
main().catch(e=>{console.error(e.stack);process.exitCode=1});
