const fs=require("node:fs"),assert=require("node:assert/strict");
const {session,base}=require("./session.cjs");
const {alpha,all,demo,subset,xml,other}=require("./p0-data.cjs");
const {a,A,B,input}=JSON.parse(fs.readFileSync("/data/p2.json"));
const prefix=id=>"v2/companies/"+id+"/",sa=session(),acc=session(),view=session(),r=sa.request;
const out="/tmp/p3/",save=(name,data)=>fs.writeFileSync(out+name,data);
const co=prefix(A),bc=prefix(B),bills=co+"invoices",tasks=co+"review-tasks",exportsPath=co+"exports";
const query=filter=>bills+"?"+new URLSearchParams(filter);
const get=(filter={},user=sa)=>user.request(query(filter));
const file=id=>exportsPath+"/"+id+"/file";
async function exportBook(name,filter,expected,user=sa,scope="filtered"){
  const data=await get(filter,user);
  const job=await user.request(exportsPath,{scope,stamp:data.stamp,...(scope==="filtered"?{filter}:scope==="mailbox"?{mailboxId:filter.mailboxId}:{})});
  assert.equal(job.bills,expected.length);assert.equal(job.lines,expected.flatMap(x=>x.items).length);
  save(name+".xlsx",await user.request(file(job.id)));
  return job;
}
async function main(){
  await sa.login();
  if(process.argv.includes("--scale"))return scale();
  await acc.login("accountant@example.org");
  if(process.argv.includes("--final"))return final();
  await view.login("viewer@example.org");
  fs.mkdirSync(out,{recursive:true});
  const email="accountant@example.org";
  const token=require("./session.cjs").takeInvite((await r(bc+"invitations",{email,role:"Viewer"})).id);
  await acc.request("v2/invitations/accept",{email,token});
  await acc.request("v2/me",null,401);await acc.login(email);
  const pages=await Promise.all([1,2,3].map(page=>get({page,pageSize:25})));
  assert.deepEqual(pages.map(p=>p.items.length),[25,25,1]);
  assert.equal(new Set(pages.flatMap(p=>p.items.map(i=>i.id))).size,51);
  const one=pages[0],first=one.items[0],path=bills+"/"+first.id;
  assert.equal(one.total,51);assert.equal(one.lines,80);assert.equal(one.amounts[0].gross,407065600);
  assert.equal(one.pending,32);assert(!JSON.stringify(one.items).includes("items"));
  assert.equal((await get()).pageSize,20);await r(query({pageSize:12}),null,400);
  await r(query({sort:"other"}),null,400);await r(query({min:1,max:0}),null,400);
  assert.equal((await get({q:"NGUOI BAN"})).total,46);
  assert.equal((await get({q:"san pham"})).total,all.filter(i=>i.items.some(x=>x.name.startsWith("Sản phẩm"))).length);
  assert.equal((await get({seller:"mau bo sung",min:1})).total,5);
  assert.equal((await get({buyer:"don vi a",series:"1C26T"})).total,46);
  assert.equal((await get({dateBasis:"received",from:"2026-12-18",to:"2026-12-18"})).total,51);
  assert.equal((await get({from:"2026-12-18"})).total,0);
  assert.equal((await get({mailboxId:a,source:"Chỉ mục cũ"})).total,0);
  assert.equal((await get({mailboxId:a,source:"XML đính kèm"})).total,51);
  assert.equal((await get({product:"mau thu",tax:"KCT"})).total,0);
  await r(query({mailboxId:(await r(bc+"invoices")).boxes[0].id}),null,404);
  const detail=await acc.request(path);
  assert.equal(detail.items.length,2);assert.equal(detail.receipts.length,3);
  assert.deepEqual(await acc.request(path+"/xml"),Buffer.from(xml(all[0])));
  const b=(await acc.request(bc+"invoices")).items[0];
  await acc.request(bc+"invoices/"+b.id+"/xml",null,403);
  await r(bc+"invoices/"+first.id,null,404);
  await r(bills+"/"+b.id+"/xml",null,404);
  await view.request(bc+"invoices",null,404);
  await view.request(path+"/xml",null,403);await view.request(exportsPath,{},403);
  await view.request(path+"/review",{},403,"PATCH");
  for(const endpoint of ["state","excel","excel?account="+alpha,"xml/"+first.id,"search","export","switch","schedule","scan","accounts"])
    await acc.request(endpoint,["state","excel","xml"].some(p=>endpoint.startsWith(p))?null:{},403);
  await acc.request("v2/invoices",null,404);
  console.log("PASS two tenants, all legacy endpoints denied, roles, receipt filters, XML bytes and 25/25/1");
  const update={version:first.version,status:"Checked",note:"TestPrivateNote"};
  const race=await Promise.all([sa,acc].map(s=>s.request(path+"/review",update,[200,409],"PATCH")));
  assert.deepEqual(race.sort(),[200,409]);assert.equal((await r(path)).history.length,1);
  assert.equal((await view.request(path)).history.length,0);
  await r(exportsPath,{scope:"filtered",filter:{},stamp:one.stamp},409);
  for(const row of pages.flatMap(p=>p.items).filter(i=>subset.some(s=>s.number===i.number))){
    await acc.request(bills+"/"+row.id+"/review",{status:"Supplement",version:row.version,note:"Kiểm tra biên bản giao hàng"},200,"PATCH");
  }
  const f={from:"2026-10-01",page:2,pageSize:20};
  const m=await get(f);
  assert.equal(m.total,46);assert.equal(m.lines,75);assert.equal(m.amounts[0].gross,368334400);
  assert.equal(m.counts.Supplement,5);
  const filtered=await get({...f,status:"Supplement"});
  assert.equal(filtered.counts.All,46);assert.equal(filtered.total,5);assert.equal(filtered.page,1);
  assert.equal(filtered.lines,8);assert.equal(filtered.amounts[0].gross,95150800);
  const review=await r(tasks+"?page=2&pageSize=25");
  assert.equal(review.items.length,7);
  const t=review.items[0],task=tasks+"/"+t.id;
  assert(t.sender);assert.equal((await view.request(task)).mail,null);
  await view.request(task,{},403,"PATCH");
  await r(task,{status:"Closed",version:t.version,note:""},400,"PATCH");
  await acc.request(task,{status:"Closed",version:t.version,note:"Đã yêu cầu XML",due:"2026-12-29"},200,"PATCH");
  await r(task,{status:"Closed",version:t.version,note:"stale"},409,"PATCH");
  assert.equal((await r(task)).history.length,1);assert.equal((await r(tasks+"?status=Open")).total,31);
  console.log("PASS concurrency conflict, audit history, viewer redaction, queue reason and counts");
  await exportBook("all",{page:2,pageSize:25},all);
  const job=await exportBook("demo",f,demo,acc);
  await r(file(job.id),null,404);
  await exportBook("subset",{...f,status:"Supplement"},subset);
  await exportBook("inbox",{mailboxId:a},all,sa,"mailbox");
  await exportBook("history",{mailboxId:one.boxes.find(x=>x.kind==="Lịch sử").id},all,sa,"mailbox");
  await exportBook("company",{},all,sa,"company");
  await exportBook("product",{product:"mau thu",number:all[0].number},[all[0]]);
  save("expected.json",JSON.stringify({all,demo,subset,inbox:all,history:all,company:all,product:[all[0]]}));
  console.log("PASS P3 export filtered, company and two different sources; owner restriction");
}
main().catch(e=>{console.error(e.stack);process.exitCode=1});

async function final(){
  const before=await get();
  const scan=await r("v2/admin/mailboxes/"+a+"/scan",{},202);
  const job=await exportBook("concurrent",{},all,acc);
  assert(scan.id);
  const expected=JSON.parse(fs.readFileSync(out+"expected.json"));
  save("expected.json",JSON.stringify({...expected,concurrent:all}));
  const member=(await r(co+"members")).items.find(x=>x.email==="accountant@example.org");
  await r(co+"members/"+member.userId+"?version="+member.version,null,200,"DELETE");
  await acc.request(file(job.id),null,401);
  await acc.login("accountant@example.org");
  await acc.request(file(job.id),null,404);
  await acc.request(bills,null,404);
  await acc.request(bills+"/"+before.items[0].id+"/xml",null,404);
  assert.equal((await acc.request(bc+"invoices")).total,1);
  const history="v2/admin/history";
  for(const source of ["special@example.org","old@example.org"]){
    if(source.startsWith("special"))await r(history+"/map",{source,revision:input.revision,companyId:A,taxId:"0000000001"});
    await r(history+"/import",{...input,source});
  }
  await r(exportsPath,{scope:"company",stamp:before.stamp},409);
  const current=await get();
  assert.equal(current.suspect,2);
  assert.equal(current.quarantine,2);
  assert.equal(current.total,53);
  assert.equal(current.amounts.length,2);
  const ranked=await r(co+"overview?currency=USD");
  assert.equal(ranked.unit,"USD");assert.equal(ranked.suppliers.length,1);
  assert.equal(ranked.suppliers[0].gross,current.amounts.find(x=>x.currency==="USD").gross);
  assert.deepEqual(ranked.totals.amounts,current.amounts);
  console.log("PASS USD ranking and separate currency totals match invoices");
  assert.equal(current.amounts.find(t=>t.currency==="VND").warnings,1);
  const special=await get({tax:"KCT"});
  assert.equal(special.total,1);assert.equal(special.lines,2);
  assert.equal((await get({tax:"0%"})).total,1);
  assert.equal((await get({tax:"0%",product:"mau thu"})).total,0);
  const single=await r(exportsPath,{scope:"filtered",filter:{tax:"KCT"},stamp:special.stamp});
  save("special.xlsx",await r(file(single.id)));
  const mix=await r(exportsPath,{scope:"company",stamp:current.stamp});
  save("mixed.zip",await r(file(mix.id)));
  save("expired-id",mix.id);
  const hash=require("./p2-data.cjs").hash(xml(all[0]));
  const dest="/data/intake/"+A.replaceAll("-","")+"/"+hash.slice(0,2)+"/"+hash+".xml";
  const original=fs.readFileSync(dest);
  try {
    fs.writeFileSync(dest,"corrupt synthetic bytes");
    await r(bills+"/"+before.items[0].id+"/xml",null,409);
    await r(exportsPath,{scope:"company",stamp:current.stamp},409);
  } finally {fs.writeFileSync(dest,original)}
  console.log("PASS corrupt XML blocks original and workbook without fallback");
  console.log("PASS concurrent scan, revocation before download, changed selection, excluded suspects and quarantine, KCT and currencies");
}
async function scale(){
  await r(file(fs.readFileSync(out+"expired-id","utf8")),null,410);
  console.log("PASS expired export refused");
  for(const params of [{sellerTaxId:"0000123456"},{product:"synthetic line 4"}]){
    const times=[];
    for(let i=0;i<6;i++){
      const start=performance.now();
      const result=await fetch(base+query({...params,page:300,pageSize:20}),{headers:{Cookie:sa.cookie()}});
      const bytes=Buffer.from(await result.arrayBuffer());
      const elapsed=performance.now()-start;
      const d=JSON.parse(bytes.toString());
      assert.equal(d.total,10000);assert.equal(d.lines,50000);assert.equal(d.items.length,20);assert.equal(d.page,300);
      assert(!bytes.includes("Synthetic line"));
      if(i)times.push(+elapsed.toFixed(2));
      if(i===5)console.log("PASS scale",params,"page 300/500 decoded bytes",bytes.length,"ms",times,"median",times.sort((a,b)=>a-b)[2]);
    }
  }
}
