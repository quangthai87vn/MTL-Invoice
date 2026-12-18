// Synthetic DNS and IMAP only. Only mount /fixture on the private Docker test project.
const fs=require("node:fs"),assert=require("node:assert/strict");
const {session,takeInvite,password,email:root}=require("./session.cjs");
const {companies}=require("./p0-data.cjs");
const keys="/data/p6-fixture.json", k=fs.existsSync(keys)?JSON.parse(fs.readFileSync(keys)):{};
const save=()=>fs.writeFileSync(keys,JSON.stringify(k),{mode:0o600});
const sa=session(),s=sa.request,admin="v2/admin/",users=admin+"users",offers=admin+"offers",boxes=admin+"mailboxes";
const email=id=>id+"@example.org",co=id=>"v2/companies/"+id;
const wait=ms=>new Promise(r=>setTimeout(r,ms));
const schedule={from:"2026-01-01",minutes:1440,portals:"off",automatic:false,paused:false};
const locate=async(r,id)=>(await r(users+"?q="+encodeURIComponent(id))).items.find(x=>x.email===id);
const modify=(r,u,operation,expected=200,grants=[])=>r(users+"/"+u.id,{version:u.adminVersion,operation,grants},expected);
async function account(r,id,name,grants=[]){
  const client=session(),address=email(id);
  let user=await locate(r,address);
  if(!user){
    const invite=await r(offers,{name,email:address,role:grants.length?"None":"Admin",grants});
    assert(!invite.token);
    const token=takeInvite(invite.id);
    assert.equal(token.length,43);
    await client.refresh();
    const body={email:address,fullName:name,password,token};
    await client.request("v2/invitations/accept",body);
    await client.request("v2/invitations/accept",body,400);
  }
  k[id]=await client.login(address,password,k[id]);save();
  if(!grants.length)assert(k[id],"missing MFA");
  return client;
}
async function profile(r,source){
  const body={name:source.name,shortName:source.name,taxId:source.mst,proposedEmail:source.mail};
  return (await r("v2/companies?q="+source.mst)).items[0]||await r("v2/companies",body);
}
async function run(r,mailbox,test){
  for(let n=0;n<160;n++){
    const item=(await r(admin+"runs?mailboxId="+mailbox)).items.find(test);
    if(item?.finishedAt){assert.equal(item.state,"Done");return item}
    await wait(250);
  }
  throw Error("worker timeout");
}
const box=async(r,id)=>(await r(boxes)).items.find(m=>m.companyId===id).current;
const probe=(r,id,x)=>r(boxes+"/test",{companyId:id,address:x.mail,host:"imap.test",password:"fixture-mail-secret"});
async function connect(r,other,id,x){
  let m=await box(r,id);
  if(!m){
    const {ticket}=await probe(r,id,x);
    const input={companyId:id,taxId:x.mst,schedule,ticket};
    await other(boxes,input,400);
    await r(boxes,{...input,taxId:"0000000000"},400);
    await r(boxes,input);
    m=await box(r,id);
  }
  return m.id;
}
async function seed(){
  const a=(await account(s,"a","Nguyễn An")).request;
  if(!k.A)assert.equal((await a("v2/me")).companies.length,0);
  const b=(await account(a,"b","Trần Bình")).request;
  assert.equal((await b("v2/me")).systemRole,"Admin");
  console.log("PASS 01 system invitations, one-use codes and MFA before companies");
  k.A=(await profile(a,companies.A)).id;save();
  k.ma=await connect(a,b,k.A,companies.A);save();
  console.log("PASS 02 first company, IMAP TLS, wrong MST and cross-session ticket rejected");
  const first=await b(co(k.A));
  assert.equal(first.createdBy,"Nguyễn An");
  await b(co(k.A),{...first,shortName:"Chi nhánh A"},200,"PATCH");
  await a(co(k.A),first,409,"PATCH");
  k.B=(await profile(b,companies.B)).id;save();
  k.mb=await connect(b,a,k.B,companies.B);save();
  assert.equal((await a("v2/me")).companies.length,2);
  const stale={...schedule,adminVersion:(await box(b,k.A)).adminVersion};
  await b(boxes+"/"+k.ma+"/schedule",stale);
  await a(boxes+"/"+k.ma+"/schedule",stale,409);
  for(const id of [k.ma,k.mb]){
    const job=await b(boxes+"/"+id+"/scan",{},202);await run(b,id,x=>x.id===job.id);
  }
  console.log("PASS 03-04 cross-admin edit and scan, stale profile and schedule rejected");
  await account(a,"c","Lê Chi");
  await account(b,"staff","Phạm Minh",[{companyId:k.A,role:"Accountant"}]);
  await account(a,"viewer","Vũ Hoa",[{companyId:k.B,role:"Viewer"}]);
  console.log("PASS 05 Admin A created C. Staff in separate companies");
}
async function login(id){
  const client=session();await client.login(email(id),password,k[id]);return client;
}
async function verify(){
  const A=await login("a"),a=A.request,b=(await login("b")).request;
  const C=await login("c"),c=C.request;
  const ua=await locate(b,email("a")),ub=await locate(a,email("b")),uc=await locate(b,email("c")),su=await locate(a,root);
  const employee=(await login("staff")).request,viewer=(await login("viewer")).request;
  const x=co(k.A),y=co(k.B);
  for(const op of ["staff","admin","super","disable","enable","revoke","promote","demote","delete","assign","reset","mfa"]){
    await modify(a,su,op,403);
  }
  for(const op of ["super","disable","staff","promote"])await modify(a,ua,op,403);
  await modify(a,ub,"super",403);
  await a("v2/auth/reset",{email:root,password,token:"fake"},403);
  await a("accounts",{address:companies.A.mail,user:companies.A.mail,port:993,host:"imap.test",password:"fixture-mail-secret",enabled:true},409);
  await a(x+"/invitations",{email:root,role:"Viewer"},403);
  await a(x+"/invitations",{email:"x@example.org",role:"Admin"},403);
  await a(offers,{email:"x@example.org",name:"Test",role:"SuperAdmin"},403);
  await a(x+"/members/"+su.id,{role:"Viewer",version:1},404,"PUT");
  await a(users+"/"+su.id,{},[404,405],"DELETE");
  A.confirm(null);await modify(a,ub,"disable",403);A.confirm(k.a);
  console.log("PASS 07-08 direct and indirect Super Admin protection, self escalation, MFA proof");
  assert.deepEqual((await employee("v2/me")).companies.map(c=>c.id),[k.A]);
  const doc=await employee(x+"/invoices");
  const other=await viewer(y+"/invoices");
  assert(doc.total>0&&other.total>0);
  for(const [r,foreign] of [[employee,y],[viewer,x]]){
    for(const path of [foreign,foreign+"/invoices",foreign+"/overview",foreign+"/review-tasks"])await r(path,null,404);
    for(const path of [users,offers,boxes,admin+"audit-events","state"])await r(path,null,403);
    await r("v2/companies",{},403);
    await r(admin+"company-reports",[],403);
  }
  await viewer(y+"/exports",{scope:"company",stamp:other.stamp},403);
  await viewer(y+"/invoices/"+other.items[0].id+"/xml",null,403);
  await employee(x+"/invoices/"+doc.items[0].id+"/xml");
  await employee(x+"/exports",{scope:"company",stamp:doc.stamp});
  await b("state");await b(admin+"quarantine");
  console.log("PASS 09 employee, viewer, archive and direct identifiers");
  const jobs=[];
  for(const base of [x,y]){
    const inv=await a(base+"/invoices");
    const job=await a(base+"/exports",{scope:"company",stamp:inv.stamp});
    assert.equal(job.bills,inv.total);assert.equal(job.lines,inv.lines);jobs.push(job.id);
    await b(base+"/exports/"+job.id+"/file",null,404);
    const m=base===x?k.ma:k.mb, filtered=await a(base+"/invoices?mailboxId="+m);
    const byMail=await a(base+"/exports",{scope:"mailbox",mailboxId:m,stamp:filtered.stamp});
    assert.equal(byMail.bills,filtered.total);
    const filteredJob=await a(base+"/exports",{scope:"filtered",filter:{mailboxId:m},stamp:filtered.stamp});
    assert.equal(filteredJob.lines,filtered.lines);
  }
  const byAdmin=await b(x+"/invoices");
  await b(x+"/invoices/"+byAdmin.items[0].id+"/xml");
  await b(x+"/exports",{scope:"company",stamp:byAdmin.stamp});
  await b(admin+"history");
  const zip=await a(admin+"company-reports",jobs);
  assert.equal(zip.slice(0,2).toString(),"PK");
  fs.writeFileSync("/tmp/mtl-bundle.zip",zip);
  await b(admin+"company-reports",jobs,404);
  console.log("PASS 11 filtered, company, mailbox, multi-company ZIP",doc.total,other.total);
  const invite=await c(offers,{name:"Chờ duyệt",email:"pending@example.org",role:"Admin"});
  const ticket=(await probe(c,k.A,companies.A)).ticket;
  const old=(await c(x+"/exports",{scope:"company",stamp:doc.stamp})).id;
  await modify(b,uc,"disable");
  await c("v2/me",null,401);
  await modify(b,uc,"enable",409);
  assert(!(await b(offers)).items.some(x=>x.id===invite.id));
  await modify(b,await locate(b,email("c")),"enable");
  const newC=(await login("c")).request;
  await newC(x+"/exports/"+old+"/file",null,410);
  await newC(boxes,{ticket,companyId:k.A,taxId:companies.A.mst,previousId:k.ma,schedule},400);
  const before=await locate(a,email("c"));
  await modify(s,before,"super");
  await modify(b,before,"disable",403);
  await modify(s,await locate(s,email("c")),"admin");
  await modify(b,await locate(b,email("c")),"staff",200,[{companyId:k.B,role:"Viewer"}]);
  const former=(await login("c")).request;
  await former(boxes,null,403);await former(x,null,404);await former(y);
  await modify(a,await locate(a,email("c")),"admin");await former("v2/me",null,401);
  console.log("PASS 06/14 lock, unlock, demote, explicit grants, stale form, sessions, old report, ticket and offer");
  const last=await box(b,k.A);
  const seen=new Set((await b(admin+"runs?mailboxId="+k.ma)).items.map(i=>i.id));
  await b(boxes+"/"+k.ma+"/schedule",{...schedule,automatic:true,adminVersion:last.adminVersion});
  await modify(b,ua,"disable");
  await a("v2/me",null,401);
  await run(b,k.ma,row=>!row.manual&&!seen.has(row.id));
  await modify(b,await locate(b,email("a")),"enable");
  await b(boxes+"/"+k.ma+"/schedule",{...schedule,adminVersion:(await box(b,k.A)).adminVersion});
  const audit=await b(admin+"audit-events?actorId="+ub.id+"&targetId="+ua.id);
  assert(audit.items.some(e=>e.result===200&&e.before&&e.after&&e.reason));
  const denied=await b(admin+"audit-events?actorId="+ua.id+"&targetId="+su.id+"&result=denied");
  assert(denied.total>=10);
  assert(!/fixture-mail-secret|Fixture-only|X-Confirm-Code/.test(JSON.stringify(await s(admin+"audit-events"))));
  k.stamp=(await b(x+"/invoices")).stamp;save();
  console.log("PASS 10 automatic schedule survives Admin lock, audit actor/target/results");
}
async function race(){
  // The test project holds an exclusive lock on Documents while the report is being generated.
  const c=(await login("c")).request,b=(await login("b")).request;
  const before=await locate(b,email("c"));
  const start=Date.now();
  const report=c(co(k.A)+"/exports",{scope:"company",stamp:k.stamp},[200,401,403]);
  await wait(1200);
  await modify(b,before,"staff");
  const result=await report;
  assert.equal(result,401);assert(Date.now()-start>1800);
  await modify(b,await locate(b,email("c")),"admin");
  const current=(await login("c")).request;
  const first=await locate(b,email("b")),second=await locate(b,email("c"));
  const results=await Promise.all([modify(b,second,"disable",[200,401]),modify(current,first,"disable",[200,401])]);
  assert.deepEqual([...results].sort(),[200,401]);
  const disabled=await locate(s,results[0]===200?email("c"):email("b"));
  assert(disabled.disabled);
  await modify(s,disabled,"enable");
  console.log("PASS demotion during in-flight Excel stopped publication and concurrent disable rechecked actor");
}
(async()=>{await sa.login();if(process.argv[2]==="prepare"){
    k.stamp=(await s(co(k.A)+"/invoices")).stamp;assert(k.stamp);save();return;
  }
  if(process.argv[2]==="revoke-b")return modify(s,await locate(s,email("b")),"revoke");if(process.argv[2]==="race")return race();if(process.argv[2]!=="verify")await seed();if(process.argv[2]!=="seed")await verify()})().catch(e=>{console.error(e.stack);process.exitCode=1});
