// Run with network disabled and the supplied demo mounted read-only outside /srv.
const {chromium} = require("/srv/.playwright/package");
const assert = require("node:assert/strict");
const fs = require("node:fs");

(async()=>{
  const browser = await chromium.launch({chromiumSandbox:true});
  try {
    const page = await browser.newPage({viewport:{width:1366,height:900},offline:true});
    const errors = [];
    page.on("pageerror", e=>errors.push(e.message));
    page.setDefaultTimeout(5000);
    await page.setContent(fs.readFileSync("/sample.html","utf8"));
    const action = key => page.locator('[data-act="'+key+'"]');
    const click = key => action(key).first().click();
    const shot = name => page.screenshot({path:"/out/"+name+".png"});
    async function download(name, count, lines, amount) {
      await click("export");
      assert((await page.textContent("#modal select option:checked")).includes(count+" hóa đơn · "+lines+" dòng hàng"));
      assert((await page.innerText("#sumex")).includes(amount));
      const [file]=await Promise.all([page.waitForEvent("download"),page.click("#edit [type=submit]")]);
      await file.saveAs("/out/"+name+".xlsx");
    }
    await shot("desktop");
    await click("nav:config");
    await click("cfg:0");
    assert(await page.locator("#edit [type=password]").isDisabled());
    await page.keyboard.press("Escape");
    await click("switch");
    await click("as:1");
    await click("nav:companies");
    await click("addcompany");
    await page.keyboard.press("Escape");
    await click("nav:users");
    await click("adduser");
    await page.keyboard.press("Escape");
    await click("switch");
    await click("as:2");
    assert.equal(await action("sync").count(),0);
    assert.equal(await action("nav:mail").locator("i").innerText(),"32");
    await action("p:2").filter({hasText:"2"}).click();
    await click("filters");
    await page.fill('[name=min]',"5000");
    await page.keyboard.press("Escape");
    await page.locator(".invNo button").first().click();
    assert(await page.locator("#modal [name=note]").isEditable());
    await shot("detail");
    await page.keyboard.press("Escape");
    assert.equal(await page.locator(".pages .active").innerText(),"2");
    await download("demo",46,75,"368.334.400");
    await click("tab:3");
    await download("subset",5,8,"95.150.800");
    await click("choose");
    assert.equal(await action("select:2").count(),0);
    await click("select:1");
    assert.equal(await action("export").count(),0);
    await page.locator(".invNo button").first().click();
    assert.equal(await page.locator("#modal [name=note], #modal [data-act^='xml:']").count(),0);
    await page.keyboard.press("Escape");
    await click("dark");
    for(const width of [1024,768,390,320]){
      await page.setViewportSize({width,height:840});
      if(width===390)await shot("mobile");
      assert(await page.evaluate(()=>document.body.scrollWidth<=innerWidth),"overflow "+width);
    }
    await click("profile");
    await click("logout");
    await page.locator("#loginform").waitFor();
    assert.deepEqual(errors,[]);
    console.log("PASS offline sample, setup, companies, users, accountant A / viewer B, page 2, two downloads, dark and responsive layouts");
  } finally {await browser.close();}
})().catch(e=>{console.error(e.stack); process.exitCode=1});
