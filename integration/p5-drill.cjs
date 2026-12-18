// Runs inside an isolated web container with synthetic data and no published port.
const fs=require("node:fs"), assert=require("node:assert/strict");
const {session,password,base}=require("./session.cjs");
const {alpha,beta,companies,all,other,xml}=require("./p0-data.cjs");
const {hash}=require("./p2-data.cjs");
const next="new@example.org", operator="pilot@example.org";
const adjustment={...all[0],number:"0000088",date:"2026-12-18",net:-120,vat:-12,total:-132,
  items:[{code:"008",name:"Điều chỉnh giảm",qty:-1,price:150,amount:-120,tax:10,discount:30}]};
const raw=x=>x===adjustment?xml(x).replace("<ThTien>","<STCKhau>30</STCKhau><ThTien>"):xml(x);
const inputs={[alpha]:all,[beta]:[other],[next]:[all[1],adjustment]};
const metadata="/data/fixture-acceptance.json",out="/tmp/results",flag=process.argv[2];
const sa=session(),r=sa.request,admin="v2/admin/",boxes=admin+"mailboxes",history=admin+"history";
const company=id=>"v2/companies/"+id+"/";
const options={from:"2026-01-01",minutes:1440,automatic:false,paused:false,portals:"off"};
const sleep=ms=>new Promise(resolve=>setTimeout(resolve,ms));
const save=(name,data)=>fs.writeFileSync(out+"/"+name,data);
const json=(name,data)=>save(name,JSON.stringify(data,null,2));
const read=path=>JSON.parse(fs.readFileSync(path,"utf8"));
const profile=(c,mail=c.mail)=>({name:c.name,shortName:c.name,taxId:c.mst,proposedEmail:mail});
function makeSource(){
  const dir="/tmp/source";
  fs.mkdirSync(dir);
  const hashes=new Set();
  for(const [source,bills] of Object.entries(inputs)){
    const ids=bills.map(x=>{
      const bytes=raw(x),id=hash(bytes);
      hashes.add(id);fs.writeFileSync(dir+"/"+id+".xml",bytes);return id;
    });
    fs.writeFileSync(dir+"/.mtl-inbox-"+source+".json",JSON.stringify(ids));
  }
  assert.equal(hashes.size,53);
  console.log("PASS P5 generated 3 read-only sources, 53 synthetic XML, one repeat across sources");
}
function periods(rows){
  const result={};
  for(const x of rows){
    const month=x.date.slice(0,7);
    const t=result[month]??={month,currency:"VND",bills:0,items:0,net:0,vat:0,gross:0,differences:0};
    t.bills++;t.items+=x.items.length;t.net+=x.net;t.vat+=x.vat;t.gross+=x.total;
  }
  return Object.values(result).sort((x,y)=>x.month.localeCompare(y.month));
}
async function connect(id,c,address,previousId=null){
  const {ticket}=await r(boxes+"/test",{companyId:id,address,host:"imap.test",password:"fixture-mail-secret"});
  return (await r(boxes,{ticket,companyId:id,taxId:c.mst,previousId,schedule:options})).id;
}
async function scan(id){
  const job=await r(boxes+"/"+id+"/scan",{},202);
  for(let n=0;n<200;n++){
    const row=(await r(admin+"runs?mailboxId="+id)).items.find(x=>x.id===job.id);
    if(row?.finishedAt){assert.equal(row.state,"Done");return row}
    await sleep(250);
  }
  throw Error("IMAP fixture timeout");
}
async function transfer(source,id,create){
  const preview=()=>r(history+"/preview?"+new URLSearchParams({source,companyId:id}));
  const list=()=>r(company(id)+"invoices");
  const before=await list(),dry=await preview();
  assert.deepEqual(dry.proposed,periods(inputs[source]));
  assert.deepEqual(dry.storageIssues,[]);
  assert.equal((await list()).stamp,before.stamp);
  const data={source,companyId:id,revision:dry.revision};
  if(create){
    assert.equal(dry.mapping,null);
    assert.equal(dry.missing.length,inputs[source].length);
    await r(history+"/map",{...data,taxId:(source===beta?companies.B:companies.A).mst});
  }else assert.equal(dry.mapping.companyId,id);
  await r(history+"/import",{...data,confirm:false},409);
  const apply=()=>r(history+"/import",{...data,confirm:true});
  let done=0;
  for(let k=0;k<4;k++){
    const batch=await apply();
    done+=batch.processed;
    assert(batch.processed<=25);
    if(!batch.remaining)break;
  }
  assert.equal(done,create?inputs[source].length:0);
  const check=await preview(),version=(await list()).stamp;
  assert.deepEqual(check.proposed,check.imported);
  for(const key of ["missing","extra","storageIssues"])assert.deepEqual(check[key],[]);
  assert.deepEqual(await apply(),{processed:0,remaining:0});
  assert.equal((await list()).stamp,version);
  return check;
}
async function download(client,id,filter={}){
  const prefix=company(id),doc=await client.request(prefix+"invoices?"+new URLSearchParams(filter));
  const job=await client.request(prefix+"exports",{scope:"filtered",stamp:doc.stamp,filter});
  const url=prefix+"exports/"+job.id+"/file";
  const bytes=await client.request(url);
  assert.equal(job.bills,doc.total);assert.equal(job.lines,doc.lines);assert.equal(bytes.slice(0,2).toString(),"PK");
  return {url,bytes};
}
const p6=fs.existsSync("/srv/wwwroot/admin.js");
async function grant(A,client,create){
  const invite=await r(company(A)+"invitations",{email:operator,role:"Accountant"});
  const token=p6?require("./session.cjs").takeInvite(invite.id):invite.token;
  if(create)await client.refresh();
  await client.request("v2/invitations/accept",{token,email:operator,...(create?{fullName:"Kế toán thử A",password}:{})});
  if(create||p6)await client.login(operator);
}
async function matrix({A,B,b},baseline){
  const a=company(A),bc=company(B),client=session(),req=client.request;
  if(baseline)await grant(A,client,true);else await client.login(operator);
  const target=(await r(bc+"invoices")).items[0], own=(await req(a+"invoices")).items[0];
  const legacyId=hash(xml(other)),file=(await download(client,A,{page:2,pageSize:25})).url;
  const outsider=(await download(sa,B)).url;
  assert.equal((await req("v2/me")).companies.length,1);
  for(const url of [bc+"invoices",bc+"overview",bc+"review-tasks",bc+"sync-summary",bc+"invoices/"+target.id+"/xml",
      a+"invoices/"+target.id,a+"invoices/"+target.id+"/xml",a+"invoices?mailboxId="+b,outsider,outsider.replace(B,A)])
    await req(url,null,404);
  for(const url of ["state","xml/"+legacyId,"excel","excel?account="+beta])await req(url,null,403);
  for(const url of ["search","export"])for(const body of [{},{filter:{account:beta}}])await req(url,body,403);
  for(const url of [a+"invoices",a+"overview",a+"review-tasks","v2/companies","v2/me"]){
    const data=await req(url);
    for(const token of [B,b,target.id,companies.B.mst,companies.B.name,other.seller,beta,"only-b"])
      assert(!JSON.stringify(data).includes(token),"foreign data on "+url);
  }
  assert.equal((await req(a+"invoices?q=chi+b")).total,0);
  await req(a+"exports",{scope:"mailbox",mailboxId:b,stamp:"invalid"},404);
  const m=(await r(a+"members")).items.find(x=>x.email===operator);
  await r(a+"members/"+m.userId+"?version="+m.version,{},200,"DELETE");
  if(p6){await req(file,null,401);await client.login(operator)}
  for(const url of [file,a+"invoices/"+own.id+"/xml",a+"invoices",a+"overview"])await req(url,null,404);
  await grant(A,client,false);
  const state=await req(file,null,[200,410]);
  if(!baseline){
    assert.equal(state,410);
    const roleFile=(await download(client,A)).url;
    const role=async role=>{
      const current=(await r(a+"members")).items.find(x=>x.userId===m.userId);
      await r(a+"members/"+m.userId,{version:current.version,role},200,"PUT");
      if(p6){await req(roleFile,null,401);await client.login(operator)}
    };
    await role("Viewer");
    await req(roleFile,null,403);
    await role("Accountant");
    await req(roleFile,null,410);
    const newFile=(await download(client,A)).url;
    await r(admin+"users/"+m.userId,{operation:"revoke",version:p6?(await r(admin+"users?q="+operator)).items[0].adminVersion:undefined});
    await req(newFile,null,401);
    const fresh=session();await fresh.login(operator);
    await fresh.request(newFile,null,410);
    await fresh.request(a+"invoices");
    json("access.json",{afterRemoval:404,afterRegrant:state,viewer:403,afterPromotion:410,revokedSession:401,newSessionOldFile:410});
  }
  if(baseline)json("access.json",{afterRemoval:404,afterRegrant:state});
  console.log("PASS P5 A-only scope, foreign identifiers, files and summary denied. Old report after re-grant HTTP",state);
  return state;
}
function fingerprints(root){
  const paths=fs.readdirSync(root,{recursive:true}).filter(x=>x.endsWith(".xml")).sort();
  return paths.map(path=>[path,hash(fs.readFileSync(root+"/"+path))]);
}
async function checkBooks(ctx,extended){
  const {A,B}=ctx, expectedA=extended?[...all,adjustment]:all;
  const summary={};
  for(const [code,id,expected] of [["A",A,expectedA],["B",B,[other]]]){
    const co=company(id),rows=await r(co+"invoices?pageSize=100");
    assert.equal(rows.total,expected.length);
    assert.equal(rows.lines,expected.flatMap(x=>x.items).length);
    assert.equal(rows.amounts[0].gross,expected.reduce((s,x)=>s+x.total,0));
    const digests=[];
    for(const row of rows.items)digests.push(hash(await r(co+"invoices/"+row.id+"/xml")));
    assert.deepEqual(digests.sort(),expected.map(x=>hash(raw(x))).sort());
    const months=periods(expected);
    for(const m of months){
      const [year,mon]=m.month.split("-").map(Number),end=new Date(Date.UTC(year,mon,0)).toISOString().slice(0,10);
      const set=await r(co+"invoices?from="+m.month+"-01&to="+end);
      assert.deepEqual([set.total,set.lines,set.amounts[0].net,set.amounts[0].vat,set.amounts[0].gross],
        [m.bills,m.items,m.net,m.vat,m.gross]);
    }
    const ranked=await r(co+"overview");
    assert.deepEqual(ranked.totals.amounts,rows.amounts);
    assert.equal(rows.quarantine,extended&&code==="B"?2:0);
    summary[code]={bills:rows.total,lines:rows.lines,months,digests,quarantine:rows.quarantine,pending:ranked.pending};
    const book=await download(sa,id,{page:2,pageSize:25});
    save(code+".xlsx",book.bytes);
    if(extended&&code==="A"){
      const adjust=rows.items.find(x=>x.number===adjustment.number);
      const data=await r(co+"invoices/"+adjust.id);
      assert.equal(data.items[0].discount,30);assert.equal(data.items[0].amount,-120);
      assert.equal(data.gross,-132);
      const first=rows.boxes.find(x=>x.id===ctx.a);
      assert(first&&first.kind==="Đã thay đổi");
      const old=await download(sa,id,{mailboxId:ctx.a});
      save("retired.xlsx",old.bytes);
      assert.equal((await r(co+"invoices?mailboxId="+ctx.n)).total,1);
    }
  }
  const sources={};
  for(const [address,owner] of [[alpha,A],[beta,B],...(extended?[[next,A]]:[])]){
    const report=await transfer(address,owner,false);
    assert.deepEqual(report.company,summary[owner===A?"A":"B"].months);
    sources[address]=report.imported;
    const slice=await r(company(owner)+"invoices?mailboxId="+report.mapping.id);
    assert.equal(slice.total,inputs[address].length);
    assert.equal(slice.amounts[0].gross,inputs[address].reduce((s,x)=>s+x.total,0));
  }
  const archive=fingerprints("/data/intake"),keys=fingerprints("/keys"),legacy=fingerprints("/data/invoices");
  for(const [path,digest] of archive)assert(path.endsWith("/"+digest+".xml"));
  assert(keys.length>0);
  const proof={summary,sources,archive,keyCount:keys.length,legacy};
  json("proof.json",proof);
  json("expected.json",{A:expectedA,B:[other],retired:all});
  console.log("PASS P5",flag,"monthly totals and SHA-256 receipts",summary.A.bills,summary.B.bills,
    "XML stored",archive.length,"legacy",legacy.length,"key count",keys.length);
  return {proof,keys};
}
async function verifyRecovery(ctx,extended){
  const cookieStatus=(await fetch(base+"v2/me",{headers:{Cookie:ctx.cookie}})).status;
  assert.equal(cookieStatus,401);
  await r(ctx.file,null,410);
  const active=(await r(boxes)).items;
  assert.equal(active.length,2);
  for(const {current:m} of active){
    assert(m.paused&&m.nextAt===null);
    await r(boxes+"/"+m.id+"/scan",{},409);
    for(let k=0;k<(extended?10:1);k++)await r(boxes+"/"+m.id+"/test",{});
  }
  const state=await r("state");
  assert.equal(state.automatic,false);assert.equal(state.busy,false);
  if(extended){
    assert.equal(state.revision,ctx.revision);
    assert.equal(state.accounts.length,1);
  }else{
    assert.equal(state.accounts.length,0);
    assert.equal((await r(company(ctx.A)+"invoices")).boxes.some(x=>x.address===next),false);
  }
  const runs=await r(admin+"runs");
  assert.equal(runs.total,ctx.runs);
  assert.deepEqual(await checkBooks(ctx,extended),ctx.saved);
  const staff=session();await staff.login(operator);
  await staff.request(company(ctx.A)+"invoices");await staff.request(company(ctx.B)+"invoices",null,404);
  json("access.json",{priorSession:cookieStatus,priorFile:410,paused:active.length,automatic:state.automatic,
    imapTests:active.length*(extended?10:1),foreignCompany:404,matchingKeyHashes:true});
  console.log("PASS P5",flag,"identical XML and keys, paused schedules, IMAP secrets usable, old sessions and reports invalid");
}
async function convert(ctx){
  const address="scoped@example.org",client=session();
  function cli(command,input=""){
    const output=require("node:child_process").execFileSync("dotnet",["MTLInvoice.Web.dll",command],
      {input:input+"\n",encoding:"utf8",stdio:["pipe","pipe","pipe"]});
    return output.trim().split("\n").pop();
  }
  if(flag==="before"){
    const {token}=await r(company(ctx.A)+"invitations",{email:address,role:"Admin"});
    await client.refresh();
    await client.request("v2/invitations/accept",{token,email:address,password,fullName:"Quản trị công ty cũ"});
    ctx.legacy=await client.login(address);
  }else await client.login(address,password,ctx.legacy);
  const before=await client.request("v2/me");
  assert.equal(before.companies.length,1);
  assert.equal(before.companies[0].role,"Admin");
  await client.request(boxes,null,403);
  await client.request(company(ctx.B)+"invoices",null,404);
  if(!p6)return;
  assert.equal(before.systemRole,"None");
  await client.request("v2/companies",profile(companies.B),403);
  const list=JSON.parse(cli("--admin-preview"));
  assert.equal(list.length,1);
  assert.equal(list[0].UserId,before.id);
  const count=(await r(admin+"users")).total;
  for(let i=0;i<2;i++){
    cli("--admin-convert","CONFIRM "+before.id);
    assert.deepEqual(JSON.parse(cli("--admin-preview")),[]);
  }
  await client.request("v2/me",null,401);
  await client.login(address,password,ctx.legacy);
  const after=await client.request("v2/me");
  assert.equal(after.systemRole,"Admin");
  assert.equal(after.companies.length,2);
  await client.request(boxes);
  assert.equal((await r(admin+"users")).total,count);
  assert.equal((await r(admin+"audit-events?targetId="+before.id+"&action=--admin-convert")).total,1);
  console.log("PASS P6 scoped Admin preserved, preview, explicit conversion twice, one audit, same users");
}
async function main(){
  if(flag==="generate")return makeSource();
  fs.mkdirSync(out,{recursive:true});
  await sa.login();
  const begin=flag==="before",ctx=begin?{}:read(metadata);
  if(flag==="rollback"||flag==="restore")return verifyRecovery(ctx,flag==="restore");
  if(flag==="restart"){
    const s=await r("state");
    assert.equal(s.automatic,false);assert.equal(s.revision,ctx.revision);
    assert.equal((await r(admin+"runs")).total,ctx.runs);
    console.log("PASS P5 persisted pause after restart");return;
  }
  if(begin){
    await r("schedule",options);
    ctx.A=(await r("v2/companies",profile(companies.A))).id;
    ctx.B=(await r("v2/companies",profile(companies.B))).id;
    ctx.a=await connect(ctx.A,companies.A,alpha);
    ctx.b=await connect(ctx.B,companies.B,beta);
    await transfer(alpha,ctx.A,true);await transfer(beta,ctx.B,true);
    await scan(ctx.a);await scan(ctx.b);
    assert.equal((await r(company(ctx.A)+"overview")).pending,32);
  }else{
    assert.equal(flag,"after");
    assert.deepEqual(fingerprints("/data/intake"),ctx.saved.proof.archive);
    await transfer(alpha,ctx.A,false);await transfer(beta,ctx.B,false);
  }
  if(process.argv[3]==="P6")await convert(ctx);
  ctx.regrantStatus=await matrix(ctx,begin);
  if(!begin){
    await scan(ctx.b);
    assert.equal((await r(admin+"quarantine")).total,2);
    await r(company(ctx.A).slice(0,-1),{...profile(companies.A,next),adminVersion:(await r("v2/me")).companies.find(x=>x.id===ctx.A).adminVersion},200,"PATCH");
    ctx.n=await connect(ctx.A,companies.A,next,ctx.a);
    await r(boxes+"/"+ctx.a+"/scan",{},404);
    await transfer(next,ctx.A,true);await scan(ctx.n);
    await r(boxes+"/"+ctx.n+"/schedule",{...options,automatic:true,adminVersion:(await r(boxes)).items.find(x=>x.companyId===ctx.A).current.adminVersion});
    for(let i=0;i<150;i++){
      const current=(await r(boxes)).items.find(x=>x.companyId===ctx.A).current;
      if(current.automatic&&!current.running&&current.nextAt&&new Date(current.nextAt)>Date.now())break;
      if(i===149)throw Error("scheduler not idle");
      await sleep(200);
    }
    await r("accounts",{address:alpha,host:"imap.test",user:alpha,port:993,password:"fixture-mail-secret",enabled:true});
    await r("schedule",{...options,automatic:true});
    for(let i=0;i<200;i++){
      const state=await r("state");
      if(!state.busy&&state.automatic&&state.revision&&!state.accounts[0].issue){ctx.revision=state.revision;break}
      await sleep(200);
    }
    assert(ctx.revision);
  }
  ctx.saved=await checkBooks(ctx,!begin);
  ctx.cookie=sa.cookie();ctx.file=(await download(sa,ctx.B)).url;
  ctx.runs=(await r(admin+"runs")).total;
  fs.writeFileSync(metadata,JSON.stringify(ctx),{mode:0o600});
}
main().catch(e=>{console.error(e.stack);process.exitCode=1});
