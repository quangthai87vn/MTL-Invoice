const {chromium}=require('/srv/.playwright/package');
const assert=require("node:assert/strict");
(async()=>{
 const b=await chromium.launch({chromiumSandbox:true});
 try {
  const page=await b.newPage({viewport:{width:1280,height:800}});
  const errors=[];
  page.on("pageerror",e=>errors.push(e.message));
  page.setDefaultTimeout(7000);
  await require("./session.cjs").browserLogin(page);
  await page.click("#legacy");
  await page.locator("#rows tr").first().waitFor();
  if(process.argv.includes("--p0")){
    await page.selectOption("#account","alpha@example.org");
    await page.click('[data-tab="saved"]');
    await page.waitForFunction(()=>document.querySelector("#total").textContent.startsWith("51 "));
    await page.click("#next");
    await page.waitForFunction(()=>document.querySelector("#page").textContent==="2 / 2");
    assert.equal(await page.locator("#rows tr").count(),11);
    await page.click("#filter");
    await page.fill("#advanced [name=series]","unused");
    await page.click("#filters .close");
    await page.click("#rows button.textlink >> nth=0");
    await page.locator("#goods tr").first().waitFor();
    await page.click("#details .close");
    const [file]=await Promise.all([page.waitForEvent("download"),page.click("#export")]);
    await file.saveAs("/tmp/p0/browser.xlsx");
    assert.equal(await page.innerText("#page"),"2 / 2");
    await page.click("#logout");
    await page.locator("#password").waitFor();
    assert.deepEqual(errors,[]);
    console.log("PASS Chromium page 2, cancelled filter, details, export, logout");
    return;
  }
  await page.screenshot({path:"/tmp/summary.png"});
  await page.selectOption("#account","beta@example.org");
  await page.waitForFunction(()=>document.querySelector("#saved").textContent==="1");
  assert((await page.getAttribute("#excel","href")).includes("beta%40example.org"));
  await page.click("#filter");
  await page.fill("#advanced [name=product]","may in");
  await page.fill("#advanced [name=tax]","8%");
  await page.fill("#advanced [name=from]","2026-02-01");
  await page.click("#advanced .primary");
  await page.waitForFunction(()=>document.querySelector("#filter span").textContent.includes("(3)"));
  await page.click("#rows button.textlink");
  assert((await page.innerText("#goods")).includes("Máy in"));
  await page.click("#details .close");
  for(const selector of ["#excel","#export","#rows a"]){
    const [d]=await Promise.all([page.waitForEvent("download"),page.click(selector)]);
    assert(!(await d.failure()));
  }
  await page.click("#setup");
  await page.screenshot({path:"/tmp/config.png"});
  assert.equal(await page.locator("#boxes strong").count(),4);
  assert.equal(await page.locator("#boxes .connect").count(),1);
  await page.click("#boxes .connect");
  assert.equal(await page.inputValue("#addForm [name=address]"),"new@example.org");
  assert.equal(await page.inputValue("#addForm [name=user]"),"new@example.org");
  assert.equal(await page.inputValue("#addForm [name=host]"),"imap.test");
  assert.equal(await page.inputValue("#addForm [name=secret]"),"");
  await page.click("#config .close");
  await page.setViewportSize({width:390,height:840});
  await page.screenshot({path:"/tmp/phone.png",fullPage:true});
  assert(await page.evaluate(()=>document.body.scrollWidth<=innerWidth));
  await page.click("#logout");
  await page.locator("#password").waitFor();
  assert.equal(errors.length,0,errors.join(", "));
  console.log("PASS Chromium login, mailbox selection, date and item filters, details, 3 downloads, settings, mobile, logout");
 }finally{await b.close();}
})().catch(e=>{console.error(e.message);process.exitCode=1});
