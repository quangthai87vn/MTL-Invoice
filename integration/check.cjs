const assert=require("node:assert/strict"),fs=require("node:fs");
const {base,session}=require("./session.cjs");
const client=session(), req=client.request;
const wait=ms=>new Promise(r=>setTimeout(r,ms));
async function idle(previous){
  for(let i=0;i<300;i++){
    const s=await req("state");
    if(!s.busy && (previous===undefined || s.revision!==previous))return s;
    await wait(200);
  }
  throw Error("scan did not finish");
}
(async()=>{
 for(const path of ["state","excel","excel?account=alpha@example.org","xml/unknown"])
   await req(path,null,401);
 for(const path of ["search","export","scan","schedule","accounts","switch","v2/auth/logout"])
   await req(path,{},401);
 await client.refresh();
 await req("v2/auth/login",{email:"root@example.org",password:"wrong"},401);
 await req("login",{password:"fixture-web-only-Docker-test-321"},404);
 await client.login();
 assert.equal((await fetch(base+"scan",{method:"POST",headers:{Cookie:client.cookie()}})).status,403);
 let s=await idle();
 if(process.argv.includes("--p0"))return require("./p0-check.cjs")(req,idle,s);
 if(!process.argv.includes("--restart")){
    await req("schedule",{automatic:false,from:"2026-01-01",portals:"off",minutes:1});
    for(const name of ["alpha","beta","empty"]){
        const address=name+"@example.org";
        await req("accounts",{address,host:"imap.test",user:address,port:993,password:"fixture-mail-secret",enabled:true});
    }
    await req("schedule",{automatic:true,from:"2026-01-01",portals:"off",minutes:1});
    await idle(s.revision);
 }
 s=await idle();
 if(process.argv.includes("--paused")){
    assert.equal(s.automatic,false);assert.equal(s.next,null);
    assert.match(s.progress,/Đã mở kết quả đã lưu/);
 }
 console.log(s.progress,s.accounts.map(a=>[a.address,a.report?.scanned,a.report?.excel?.count,a.issue]));
 assert(!JSON.stringify(s).includes("fixture-mail-secret"));
 assert(s.accounts.every(a=>!a.issue));
 assert.equal(s.summary.excel.count,2);assert.equal(s.summary.excel.itemCount,2);
 assert.deepEqual(s.accounts.map(a=>a.report.excel.count),[2,1,0]);
 assert.equal(s.summary.reviews,1);assert.equal(s.summary.scanned,4);
 const q={filter:{account:"beta@example.org",product:"may in",tax:"8%"}};
 const hit=await req("search",q);assert.equal(hit.bills,1);assert.equal(hit.amount,108000);
 assert.equal((await req("search",{filter:{product:"may in",tax:"10%"}})).count,0);
 const xml=await req("xml/"+hit.items[0].id);
 assert(xml.toString().includes("0001"));
 for(const a of s.accounts){
   const x=await req("excel?account="+a.address);
   assert.equal(x.toString("utf8",0,2),"PK");
 }
 await req("excel?account=unknown@example.org",null,404);
 const x=await req("export",q);assert.equal(x.toString("utf8",0,2),"PK");
 fs.writeFileSync("/tmp/filter.xlsx",x);
 if(process.argv.includes("--pause")||process.argv.includes("--paused")){
    await req("schedule",{automatic:false,from:"2026-01-01",portals:"off",minutes:1});
    console.log("PASS manual mode, snapshot, mailbox Excel, XML and filters");
    return;
 }
 await req("scan",{},202);s=await idle(s.revision);
 assert.equal(s.summary.created,0);assert.equal(s.summary.excel.updated,false);
 assert(s.accounts.every(a=>a.report.excel.updated===false));
 console.log("PASS IMAP TLS, login, CSRF, 3 accounts, duplicate, XML, filters, Excel, review and rescan");
})().catch(e=>{console.error(e.stack);process.exitCode=1;});
