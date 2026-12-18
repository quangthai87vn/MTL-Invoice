const fs=require("node:fs"),assert=require("node:assert/strict");
const {session,password}=require("./session.cjs");
const {hash}=require("./p2-data.cjs"),{alpha,beta,companies,all,xml}=require("./p0-data.cjs");
const sa=session(),r=sa.request,admin="v2/admin/",boxes=admin+"mailboxes",history=admin+"history";
const schedule={from:"2026-01-01",minutes:7,portals:"off",automatic:false,paused:false};
const wait=ms=>new Promise(ok=>setTimeout(ok,ms));
const info=async()=> (await r(boxes)).items;
const changeSchedule=async(id,edits={})=>{
  const current=(await info()).find(row=>row.current?.id===id).current;
  return r(boxes+"/"+id+"/schedule",{...schedule,...edits,adminVersion:current.adminVersion});
};
const summary=co=>r("v2/companies/"+co+"/sync-summary");
const scan=async id=>(await r(boxes+"/"+id+"/scan",{},202)).id;
async function finish(id,state="Done"){
  for(let n=0;n<150;n++){
    const item=(await r(admin+"runs")).items.find(x=>x.id===id);
    if(item?.finishedAt){assert.equal(item.state,state,item.error||item.state);return item}
    await wait(200);
  }
  throw Error("scan timeout");
}
async function connect(co,company,previousId=null){
  const probe={companyId:co,address:company.mail,host:"imap.test",password:"fixture-mail-secret"};
  await r(boxes+"/test",{...probe,password:"invalid"},400);
  const {ticket}=await r(boxes+"/test",probe);
  const body={ticket,companyId:co,previousId,taxId:company.mst,schedule};
  await r(boxes,{...body,taxId:"wrong"},400);
  const box=await r(boxes,body);
  await r(boxes,body,400);
  await r(boxes+"/"+box.id+"/test",{});
  return box.id;
}
const old="old@example.org";
async function main(){
  await sa.login();
  if(process.argv.length===2){
    const profile=({name,mst,mail})=>({name,shortName:name,taxId:mst,proposedEmail:mail});
    const A=(await r("v2/companies",profile(companies.A))).id,B=(await r("v2/companies",profile(companies.B))).id;
    assert.equal((await info()).length,2);
    const a=await connect(A,companies.A),b=await connect(B,companies.B);
    assert(!JSON.stringify(await info()).includes("fixture-mail-secret"));
    for(const role of ["Admin","Accountant","Viewer"]){
      const client=session(),email=role.toLowerCase()+"@example.org";
      const invite=await r("v2/companies/"+A+"/invitations",{email,role:role==="Admin"?"Viewer":role});
      const token=require("./session.cjs").takeInvite(invite.id);
      await client.refresh();
      await client.request("v2/invitations/accept",{email,password,token,fullName:role});
      const authenticator=await client.login(email);
      if(role==="Admin"&&authenticator)fs.writeFileSync("/tmp/fixture-admin-mfa",authenticator,{mode:0o600});
      await client.request("v2/companies/"+A+"/sync-summary");
      await client.request("v2/companies/"+B+"/sync-summary",null,404);
      for(const p of ["mailboxes","quarantine","history","history/preview?source=beta","runs"])
        await client.request(admin+p,null,403);
      for(const p of ["mailboxes/test","mailboxes","mailboxes/"+a+"/test","mailboxes/"+a+"/schedule","mailboxes/"+a+"/scan","history/map","history/import"])
        await client.request(admin+p,{},403);
    }
    console.log("PASS IMAP TLS test required, ticket single use, three non-SA roles denied all intake APIs");
    const inv=await r(history);
    assert(inv.mounted);
    assert(inv.sources.some(x=>x.name===alpha&&x.count===51&&x.workbook==="Khớp SHA-256"),JSON.stringify(inv.sources));
    assert(inv.sources.find(x=>x.name==="corrupt@example.org").problem);
    const revision=inv.revision;
    const preview=await r(history+"/preview?source="+alpha+"&companyId="+A);
    assert.equal(preview.proposed.reduce((n,x)=>n+x.gross,0),407065600);
    assert.equal(preview.missing.length,51);assert.equal((await summary(A)).items,0);
    for(const [source,companyId,taxId] of [[alpha,A,companies.A.mst],[beta,B,companies.B.mst],[old,A,companies.A.mst]]){
      const body={source,companyId,taxId,revision};
      await r(history+"/map",{...body,taxId:"wrong"},400);
      await r(history+"/map",body);
      await r(history+"/map",body,409);
    }
    const input={source:alpha,companyId:A,revision,confirm:true};
    await r(history+"/import",{...input,companyId:B},409);
    await r(history+"/import",{...input,revision:"stale"},409);
    assert.deepEqual(await r(history+"/import",input),{processed:25,remaining:26});
    fs.writeFileSync("/data/p2.json",JSON.stringify({a,b,A,B,input}));
    console.log("PASS immutable mappings, preview read-only and 25 durable checkpoints");
    return;
  }
  const {a,b,A,B,input}=JSON.parse(fs.readFileSync("/data/p2.json"));
  if(process.argv.includes("--restored")){
    const next=(await info()).find(x=>x.companyId===A).current;
    await r(boxes+"/"+next.id+"/test",{});
    const proof=await r(history+"/preview?source="+alpha);
    assert.equal(proof.revision,input.revision);
    assert.deepEqual(proof.imported,proof.proposed);
    assert.equal((await summary(A)).totals.find(x=>x.currency==="VND").count,51);
    assert.equal((await r(admin+"quarantine")).total,5);
    console.log("PASS restored intake, ledger, quarantine, Vault, MFA, mailbox credentials and original history");
    return;
  }
  if(process.argv.includes("--resume")){
    const legacy=session(),key=await legacy.login("admin@example.org");
    assert(key);fs.writeFileSync("/tmp/fixture-admin-mfa",key,{mode:0o600});
    assert.equal((await legacy.request("v2/me")).systemRole,"None");
    assert.equal((await legacy.request("v2/companies/"+A)).role,"Admin");
    await legacy.request(boxes,null,403);
    await legacy.request("v2/companies/"+B,null,404);
    assert.deepEqual(await r(history+"/import",input),{processed:25,remaining:1});
    assert.deepEqual(await r(history+"/import",input),{processed:1,remaining:0});
    assert.deepEqual(await r(history+"/import",input),{processed:0,remaining:0});
    const proof=await r(history+"/preview?source="+alpha);
    assert.deepEqual(proof.imported,proof.proposed);
    assert.deepEqual(proof.missing,[]);assert.deepEqual(proof.extra,[]);
    assert.deepEqual(proof.storageIssues,[]);
    const digest=hash(xml(all[0]));
    const dest="/data/intake/"+A.replaceAll("-","")+"/"+digest.slice(0,2)+"/"+digest+".xml";
    fs.writeFileSync(dest,"corrupt fixture");
    assert.deepEqual((await r(history+"/preview?source="+alpha)).storageIssues,[{hash:digest,reason:"Corrupt"}]);
    await r(history+"/import",input,409);
    assert.equal(fs.readFileSync(dest,"utf8"),"corrupt fixture");
    fs.unlinkSync(dest);
    assert.deepEqual((await r(history+"/preview?source="+alpha)).storageIssues,[{hash:digest,reason:"Missing"}]);
    assert.deepEqual(await r(history+"/import",input),{processed:1,remaining:0});
    assert.equal(hash(fs.readFileSync(dest)),digest);
    console.log("PASS detect corrupt target without overwriting, repair missing target from verified original");
    assert.equal((await summary(A)).items,80);
    console.log("PASS resume after restart, 51 invoices / 80 lines, four periods, no extra rows");
    const first=await scan(a);
    await r(boxes+"/"+a+"/scan",{},409);
    const second=await scan(b);
    const done=await finish(first);
    assert.equal(done.received,52);
    await finish(second);
    const aa=await summary(A);
    assert.equal(aa.pending,32);assert.equal(aa.items,80);assert.equal(aa.totals[0].gross,407065600);
    assert.equal((await summary(B)).totals[0].gross,825000);
    assert.equal((await finish(await scan(a))).processed,0);
    for(const x of all){
      const digest=hash(xml(x));
      assert.equal(hash(fs.readFileSync("/data/intake/"+A.replaceAll("-","")+"/"+digest.slice(0,2)+"/"+digest+".xml")),digest);
    }
    await changeSchedule(a,{paused:true});
    await r(boxes+"/"+a+"/scan",{},409);
    await changeSchedule(a);
    console.log("PASS same XML in IMAP and legacy, distinct deliveries, per-box lock, pause, replay and original bytes");
    return;
  }
  if(process.argv.includes("--failure")){
    const lost=await scan(b);
    const active=await scan(a);
    await finish(lost,"Failed");await finish(active);
    assert((await info()).find(x=>x.companyId===B).current.issue);
    assert.equal((await summary(B)).totals[0].gross,825000);
    assert.equal((await summary(A)).pending,33);
    assert.equal((await r("v2/companies/"+B+"/overview")).mailIssue,true);
    const taskPath="v2/companies/"+A+"/review-tasks";
    const portal=(await r(taskPath+"?q=MISA")).items[0];
    assert(portal,"expected synthetic link");
    const detail=taskPath+"/"+portal.id;
    assert.equal((await r(detail)).canRetry,false);
    // Preview eligibility without sending any link. Turn off portals before requesting a scan.
    await changeSchedule(a,{portals:"misa"});
    assert.equal((await r(detail)).canRetry,true);
    await changeSchedule(a);
    await r(detail+"/retry?version="+portal.version,{},409);
    console.log("PASS isolated IMAP failure, dashboard warning, eligible retry and revoked portal policy");
    return;
  }
  await finish(await scan(a));await finish(await scan(b));
  assert((await info()).every(x=>x.current.validity===101&&!x.current.issue));
  const hold=await r(admin+"quarantine");
  assert.equal(hold.total,2);
  assert(hold.items.every(x=>x.companyId===B));
  assert.equal((await summary(B)).totals[0].gross,825000);
  assert.equal((await summary(A)).totals[0].count,51);
  assert.equal((await summary(A)).pending,33);
  for(const [source,companyId] of [[beta,B],[old,A],["(unassigned)",null]]){
    const cmd={...input,source,companyId};
    await r(history+"/import",cmd);
    assert.equal((await r(history+"/import",cmd)).processed,0);
  }
  const check=await summary(A);
  assert.equal(check.suspect,2);assert.equal(check.items,82);
  assert.equal(check.totals.find(x=>x.currency==="VND").gross,407065600);
  assert.equal(check.totals.find(x=>x.currency==="USD").count,1);
  assert.equal((await r(admin+"quarantine")).total,5);
  const audit=await r(history+"/preview?source="+old);
  assert.equal(audit.rows.filter(x=>x.state==="Suspect").length,2);
  assert.equal(audit.rows.filter(x=>x.state==="Review").length,2);
  assert.equal(audit.rows.filter(x=>x.state==="Missing").length,1);
  assert.deepEqual(audit.proposed,audit.imported);
  assert.equal(input.revision,(await r(history)).revision);
  console.log("PASS UIDVALIDITY reset, missing or wrong buyer, unknown origin, missing XML, duplicates, USD separate");
  const mail="new@example.org";
  await r("v2/companies/"+A,{name:"Công ty MTL Technology",shortName:"MTL Technology",proposedEmail:mail,adminVersion:(await r("v2/companies/"+A)).adminVersion,taxId:companies.A.mst},200,"PATCH");
  assert.equal((await info()).find(x=>x.companyId===A).current.id,a);
  const replacement=await connect(A,{...companies.A,mail},a);
  assert.notEqual(a,replacement);
  await r(boxes+"/"+a+"/scan",{},404);
  await changeSchedule(replacement,{automatic:true});
  for(let n=0;n<100;n++){
    if((await info()).find(x=>x.companyId===A).current.lastUid===1)break;
    await wait(200);
  }
  assert.equal((await info()).find(x=>x.companyId===A).current.lastUid,1);
  assert.equal((await summary(A)).totals.find(x=>x.currency==="VND").count,51);
  assert.equal((await r(history+"/preview?source="+alpha)).mapping.companyId,A);
  assert.equal((await summary(A)).pending,check.pending+1);
  const run=(await r(admin+"runs?mailboxId="+replacement)).items[0];
  assert.equal((await finish(run.id)).received,2);
  console.log("PASS mixed ZIP, replacement mailbox, automatic schedule and stable historical owner");
}
main().catch(e=>{console.error(e.stack);process.exitCode=1});
