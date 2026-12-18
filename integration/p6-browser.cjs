const {chromium}=require("/srv/.playwright/package");
const fs=require("node:fs"),assert=require("node:assert/strict");
const {browserLogin,session,otp,password}=require("./session.cjs");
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
async function readLink(p){
  const field=p.locator("#invitationLink");
  const link=await field.inputValue();
  assert(/^http:\/\/localhost:8080\/#invite=[a-zA-Z0-9_-]{43}$/.test(link),"expected a full invitation URL");
  await check(p,320,"invitation link");
  await click(p,"p6:copy");
  await p.locator("#copyStatus").waitFor();
  assert(/Đã sao chép|Ctrl\+C/.test(await p.locator("#copyStatus").textContent()));
  await close(p);assert.equal(await field.count(),0);
  return link;
}
async function redeem(browser,link,email,manager){
  const p=await browser.newPage({viewport:{width:390,height:844}});
  p.setDefaultTimeout(8000);
  const token=link.split("#invite=")[1];
  let leaked=false;
  p.on("request",r=>{if(r.url().includes(token))leaked=true});
  await p.goto(link);
  const form=p.locator("#box");
  await form.locator("[name=email]").fill(email);
  assert(!p.url().includes("#")&&!leaked);
  assert(!await p.evaluate(t=>JSON.stringify([localStorage,sessionStorage]).includes(t),token));
  assert.equal(await form.locator("[name=token]").count(),0);
  if(!manager)await form.locator("[name=fullName]").fill("Nhân viên mới");
  else assert.equal(await form.locator("[name=fullName]").count(),0);
  await form.locator("[name=password]").fill(password);
  await form.locator("[type=submit]").click();
  await p.locator("#signinNote").waitFor();
  assert.equal(await p.inputValue("#email"),email);
  assert.equal(await p.inputValue("#password"),"");
  await p.fill("#password",password);await p.click("#signin [type=submit]");
  if(manager){
    await p.waitForSelector("#enroll");
    const key=(await p.textContent("#enroll")).split(" ").pop();
    await p.fill("#code",otp(key));await p.click("#signin [type=submit]");
  }
  await p.waitForSelector("#shell");
  assert.equal(await p.locator(selector("nav:accounts")).count(),manager?1:0);
  assert(!leaked);
  await p.goto(link);
  await p.locator("#box .error").waitFor();
  assert(!p.url().includes("#"));
  await p.close();
}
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
  const companyLink=await readLink(p);
  await nav(p,"accounts");await nav(p,"offers");await p.getByText("onboard@example.org").waitFor();
  await nav(p,"accounts");
  await click(p,"p6:new");await fill("name","Quản lý mới");await fill("email","new-manager@example.org");
  await p.selectOption('#box [name="role"]',"Admin");await proof();await submit();
  const initial=await readLink(p);await nav(p,"offers");
  await p.getByText("new-manager@example.org").waitFor();
  await p.locator("tr").filter({hasText:"new-manager@example.org"}).getByText("Tạo lại liên kết").click();
  await proof();await submit();
  const newLink=await readLink(p);
  assert(initial!==newLink);
  const guest=session();await guest.refresh();
  await guest.request("v2/invitations/preview",{token:initial.split("#invite=")[1]},400);
  await p.goto(newLink);
  await p.getByText("Đang đăng nhập tài khoản khác").waitFor();await close(p);
  const browser=p.context().browser();
  await redeem(browser,companyLink,"onboard@example.org",false);
  await redeem(browser,newLink,"new-manager@example.org",true);
  console.log("PASS one-time links, copy, rotate, wrong session, register, sign in, MFA, reject replay");
  console.log("PASS wizard company, IMAP, MST confirmation, staff and system invitations through UI");
}
async function pendingLinks(browser){
  const admin=session(),viewer=session(),guest=session();
  await admin.login("a@example.org",password,k.a);
  await viewer.login("viewer@example.org",password,k.viewer);
  await guest.refresh();
  const api=admin.request,offers="v2/admin/offers",preview="v2/invitations/preview",accept="v2/invitations/accept";
  const email="pending-link@example.org";
  const pending=await api(offers,{name:"Người dùng mới",role:"None",email,grants:[{companyId:k.A,role:"Viewer"}]});
  assert(!pending.token);
  const path=offers+"/"+pending.id+"/link";
  await guest.request(preview,{token:pending.id},400);
  await guest.request(accept,{token:pending.id,email,password},400);
  await guest.request(path,{},401);
  await viewer.request(path,{},403);
  admin.confirm(null);await api(path,{},403);admin.confirm(k.a);
  const p=await browser.newPage({viewport:{width:1440,height:900}});
  p.setDefaultTimeout(8000);
  await browserLogin(p,"a@example.org",k.a);
  await nav(p,"accounts");await nav(p,"offers");
  await p.locator("tr").filter({hasText:email}).getByText("Tạo liên kết").click();
  await p.fill('#box [name="confirmCode"]',otp(k.a));await p.click("#box [type=submit]");
  const link=await readLink(p),token=link.split("#invite=")[1];
  await p.close();
  await api(path,{previousIssuedAt:null},409);
  const list=await api(offers);
  assert(!JSON.stringify(list).includes(token));
  const record=list.items.find(r=>r.id===pending.id);
  assert(record.deliveredAt&&!record.digest&&!record.token);
  assert.equal(Date.parse(record.expires),Date.parse(pending.expires));
  assert(!JSON.stringify(await api("v2/admin/audit-events?targetId="+pending.id)).includes(token));
  assert.deepEqual(await guest.request(preview,{token}),{existing:false,needsName:false,matches:false});
  await guest.request(accept,{token,email:"wrong@example.org",password},400);
  const manual=await browser.newPage();
  manual.setDefaultTimeout(8000);
  await manual.goto("http://localhost:8080/");
  await manual.click("#login [data-act=join]");
  const submit=()=>manual.click("#box [type=submit]");
  await manual.fill("#box [name=token]",pending.id);await submit();
  await manual.getByText("Bạn đã nhập ID lời mời.",{exact:false}).waitFor();
  await manual.fill("#box [name=token]",link);await submit();
  await manual.fill("#box [name=email]",email);
  await manual.fill("#box [name=password]",password);await submit();
  await manual.waitForSelector("#signinNote");await manual.close();
  await api(path,{previousIssuedAt:record.deliveredAt},404);
  await guest.login(email);
  const user=await guest.request("v2/me");
  assert.equal(user.fullName,"Người dùng mới");
  assert.equal(user.companies[0].id,k.A);assert.equal(user.companies[0].role,"Viewer");
  const scope=id=>"v2/companies/"+id+"/invitations";
  const company=await api(scope(k.B),{email,role:"Accountant",issueLink:true});
  const change="/"+company.id+"/link";
  await api(scope(k.A)+change,{},404);
  await viewer.request(scope(k.B)+change,{},403);
  const last=(await api(scope(k.B))).items.find(r=>r.id===company.id);
  const next=await api(scope(k.B)+change,{previousIssuedAt:last.deliveredAt});
  await guest.request(preview,{token:company.token},400);
  const existing=await browser.newPage();
  existing.setDefaultTimeout(8000);
  await existing.goto("http://localhost:8080/#invite="+next.token);
  await existing.locator("#signinNote").waitFor();
  await existing.fill("#email",email);await existing.fill("#password",password);
  await existing.click("#signin [type=submit]");
  await existing.getByRole("button",{name:"Nhận phân công",exact:true}).click();
  await existing.getByText("Đã nhận phân công.",{exact:false}).waitFor();await existing.close();
  await guest.login(email);
  assert((await guest.request("v2/me")).companies.some(c=>c.id===k.B&&c.role==="Accountant"));
  const cancel=await api(offers,{name:"Hủy",email:"cancel@example.org",role:"Admin",issueLink:true});
  await api(offers+"/"+cancel.id,{},200,"DELETE");
  await guest.request(preview,{token:cancel.token},400);
  await api(offers+"/"+cancel.id+"/link",{},404);
  console.log("PASS pending UUID recovery, MFA, scope, stale link, manual entry, existing account, cancelled invitation");
}
async function publicAssets(browser){
  const context=await browser.newContext();
  try{
    for(const [path,count] of [["/",9],["/legacy.html",2]]){
      const url="http://localhost:8080"+path;
      const response=await context.request.get(url);
      assert.equal(response.status(),200);
      const links=[...(await response.text()).matchAll(/(?:src|href)="(\/[\w-]+\.(?:js|css))\?v=([a-f0-9]{16})"/g)];
      assert.equal(links.length,count,"missing versioned asset on "+path);
      for(const [,asset,version] of links){
        const file=await context.request.get(new URL(asset+"?v="+version,url).href);
        assert.equal(file.status(),200,asset);
        const sha=require("node:crypto").createHash("sha256").update(await file.body()).digest("hex");
        assert.equal(sha.slice(0,16),version,asset);
      }
    }
    console.log("PASS public HTML, CSS and JS readable and versioned by content");
  }finally{await context.close()}
}
async function main(){
  const browser=await chromium.launch({chromiumSandbox:true});
  const errors=[];let menu;
  try{
    await publicAssets(browser);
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
    await pendingLinks(browser);
    assert.deepEqual(errors,[]);
    console.log("PASS 13/15 same menus, protected account, drawer, six views x two admins x two themes x six widths, staff navigation");
  }finally{await browser.close()}
}
main().catch(e=>{console.error(e.stack);process.exitCode=1});
