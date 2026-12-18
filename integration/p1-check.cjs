const {session,base,email,password}=require("./session.cjs");
const {spawnSync}=require("node:child_process");
const fs=require("node:fs"),assert=require("node:assert/strict");
const sa=session(),req=sa.request;
const co="v2/companies",people="v2/admin/users",accept="v2/invitations/accept",login="v2/auth/login";
const profile=(name,taxId,shortName)=>({name,shortName,taxId,proposedEmail:"hd"+taxId+"@example.org"});
const address=user=>user+"@example.org";
const assign=async(client,path,user,role,expected=200)=>{
  const result=await client.request(path+"/invitations",{email:address(user),role},expected);
  if(expected===200)return {token:require("./session.cjs").takeInvite(result.id)};
};
const version=async id=>(await req(people)).items.find(x=>x.id===id).adminVersion;
const join=(client,user,token)=>({fullName:user==="ha"?"Nguyễn Thu Hà":user,email:address(user),token,password});
async function create(path,user,role){
  const token=role==="Admin"?require("./session.cjs").takeInvite((await req("v2/admin/offers",{name:user,email:address(user),role})).id):(await assign(sa,path,user,role)).token;
  const client=session();
  await client.refresh();
  await client.request(accept,join(client,user,token));
  await client.request(accept,join(client,user,token),400);
  const key=await client.login(address(user));
  assert.equal(!!key,role==="Admin");
  return {client,key,id:(await client.request("v2/me")).id};
}
async function forbidden(client,hash){
  for(const [name,body] of [
    ["state"],["xml/"+hash],["scan",{}],["schedule",{}],["accounts",{}],["switch",{}],
    ["excel"],["excel?account="],["excel?account=beta@example.org"],
    ["search",{}],["search",{filter:{account:"beta@example.org"}}],["export",{filter:{account:""}}]
  ]){
    const result=await client.request(name,body,403);
    assert.equal(result.length,0,"legacy response must be empty");
  }
}
async function run(){
  const guest=session();
  await guest.refresh();
  await guest.request("v2/me",null,401);
  assert.equal((await fetch(base+"state",{headers:{Cookie:"mtl.session=obsolete"}})).status,401);
  for(const username of ["absent@example.org",email]){
    const res=await guest.request(login,{email:username,password:"fixture-web-only-Docker-test-321"},401);
    assert.equal(res.length,0);
  }
  const challenge=await guest.request(login,{email,password});
  assert(challenge.mfa&&!challenge.setup);
  await guest.request("state",null,401);
  await guest.request(login,{email,password,code:"invalid"},401);
  await sa.login();
  const root=(await req("v2/me")).id;
  assert.equal((await req(people)).total,1);
  await req(people+"/"+root,{operation:"disable",version:await version(root)},403);
  const a=profile("Công ty TNHH MTL Technology","0100000001","MTL Technology");
  const b=profile("Công ty Máy tính An Phát","0100000002","An Phát");
  const c=profile("Thương mại Minh An","0100000003","Minh An");
  const A=co+"/"+(await req(co,a)).id,B=co+"/"+(await req(co,b)).id,C=co+"/"+(await req(co,c)).id;
  await req(A,{...a,name:"Sai"},403,"PATCH","");
  await req(co,b,403,"POST","bad");
  await req("schedule",{automatic:false},403,"POST","");
  assert.equal((await req(A)).name,a.name);
  const admin=await create(A,"admin","Admin"),r=admin.client.request;
  const ha=await create(A,"ha","Accountant"),h=ha.client.request;
  const viewer=await create(A,"viewer","Viewer"),v=viewer.client.request;
  const m=A+"/members/"+ha.id;
  await r(m,{role:"Viewer",version:1},403,"PUT","");
  await r(m+"?version=1",{},403,"DELETE","bad");
  await r(m,{role:"Admin",version:1},403,"PUT");
  await r(m,{role:null,version:1},403,"PUT");
  await r(A+"/members/"+admin.id,{role:"Viewer",version:1},404,"PUT");
  await r(B+"/members/"+ha.id,{role:"Viewer",version:1},404,"PUT");
  await h(people+"/"+admin.id,{operation:"disable"},403);
  await assign(admin.client,A,"another","Admin",403);
  await r(A+"/members/"+root,{role:"Admin",version:1},404,"PUT");
  await v(A,{...a,superAdmin:true},403,"PATCH");
  await v(co,c,403);
  const branch=profile("Chi nhánh Mỹ Tho","0100000001-001","Mỹ Tho");
  await r(co,{...branch,taxId:b.taxId},409);
  await r(co,{...branch,proposedEmail:b.proposedEmail.toUpperCase()},409);
  const D=co+"/"+(await r(co,branch)).id;
  const info=await r(D);
  assert.equal(info.taxId,branch.taxId);assert.equal(info.role,"Admin");assert.equal(info.status,"Pending");
  await r(D,{...branch,shortName:"Mỹ Tho Laptop",adminVersion:info.adminVersion} ,200,"PATCH");
  await r(D,{...branch,taxId:"0999999999"},400,"PATCH");
  console.log("PASS P1.02/03/07/08 authentication, MFA, CSRF, admin scope, duplicate profile and branch");
  const {token}=await assign(sa,B,"ha","Viewer");
  await guest.request(accept,join(guest,"ha",token),400);
  await v(accept,{email:address("ha"),token},400);
  await h(accept,{email:address("viewer"),token},400);
  await h(B,null,404);
  await h(accept,{email:address("ha"),token,superAdmin:true,password:"ignored"});
  await h("v2/me",null,401);await ha.client.login(address("ha"));
  await h(accept,{email:address("ha"),token},400);
  const user=await h("v2/me");
  assert.equal(user.superAdmin,false);
  assert.deepEqual(user.companies.map(x=>x.role).sort(),["Accountant","Viewer"]);
  assert.equal((await h(A)).role,"Accountant");assert.equal((await h(B)).role,"Viewer");
  for(const path of [C,C+"/members",C+"/audit-events"])await h(path,null,404);
  assert.equal((await h(co+"?q=Minh")).total,0);
  await h(A+"/audit-events",null,403);await h("v2/admin/audit-events",null,403);
  await h(people,null,403);
  const hash=(await req("search",{filter:{account:"beta@example.org"}})).items[0].id;
  assert(hash);assert((await req("xml/"+hash)).length>0);
  for(const staff of [ha,viewer])await forbidden(staff.client,hash);
  const member=A+"/members/"+viewer.id;
  await r(member,{role:"Accountant",version:1},200,"PUT");
  await v("v2/me",null,401);await viewer.client.login(address("viewer"));
  assert.equal((await v(A)).role,"Accountant");
  await r(member+"?version=1",{},409,"DELETE");
  await r(member,{role:"Viewer",version:1},409,"PUT");
  await r(member,{role:"Viewer",version:2},200,"PUT");
  await v("v2/me",null,401);await viewer.client.login(address("viewer"));
  assert.equal((await v(A)).role,"Viewer");
  const no=await create(A,"none","Viewer");
  await r(A+"/members/"+no.id+"?version=1",{},200,"DELETE");
  await no.client.request("v2/me",null,401);await no.client.login(address("none"));
  assert.equal((await no.client.request("v2/me")).companies.length,0);
  await forbidden(no.client,hash);
  await assign(sa,A,"none","Admin",403);
  await r(people+"/"+no.id,{operation:"admin",version:await version(no.id)});
  await no.client.request("v2/me",null,401);
  const key=await no.client.login(address("none"));assert(key);
  assert.equal((await no.client.request(A)).role,"Admin");
  await r(people+"/"+no.id,{operation:"staff",version:await version(no.id),grants:[]});
  await no.client.request("v2/me",null,401);await no.client.login(address("none"),password,key);
  assert.equal((await no.client.request("v2/me")).companies.length,0);
  await forbidden(no.client,hash);
  console.log("PASS live role changes, stale versions and mandatory MFA after re-assignment");
  const outsider=await create(C,"outside","Viewer");
  await r(A+"/members/"+outsider.id,{role:"Viewer",version:1},404,"PUT");
  const events=await r(A+"/audit-events");
  assert(events.items.some(e=>e.result===403));
  assert(events.items.every(e=>e.companyId===infoId(A)));
  for(const value of [token,admin.key,password,"fixture-mail-secret",infoId(C),c.name,outsider.id])
    assert(!JSON.stringify(events).includes(value));
  const pending=await assign(admin.client,A,"expired","Viewer");
  fs.writeFileSync("/tmp/p1-state",JSON.stringify({A,B,ha:ha.id,root,hash,expired:pending.token}),{mode:0o600});
  console.log("PASS P1.04/06/09/13 nine legacy APIs, four restricted identities, cross-company IDs, audit redaction");
}
const infoId=path=>path.split("/").pop();
async function final(){
  const {A,B,root,hash,expired}=JSON.parse(fs.readFileSync("/tmp/p1-state"));
  const guest=session();
  await guest.refresh();
  await guest.request(accept,join(guest,"expired",expired),400);
  await sa.login();
  const user=session(),another=session();
  const addr=address("viewer");
  await user.login(addr);await another.login(addr);
  const id=(await user.request("v2/me")).id,manage=people+"/"+id;
  const replay=async cookie=>assert.equal((await fetch(base+"v2/me",{headers:{Cookie:cookie}})).status,401);
  const old=user.cookie();
  await user.request("v2/auth/password",{current:password,password:password+"1"});
  await replay(old);await replay(another.cookie());
  await user.login(addr,password+"1");
  const reset=spawnSync("dotnet",["MTLInvoice.Web.dll","--reset-code"],{encoding:"utf8",input:addr+"\n"});
  assert.equal(reset.status,0);
  const token=reset.stdout.trim().split(/\r?\n/).pop();
  const body={email:addr,password,token};
  await guest.request("v2/auth/reset",body);
  await guest.request("v2/auth/reset",body,400);
  await replay(user.cookie());
  for(const op of ["revoke","disable"]){
    await user.login(addr);
    await req(manage,{operation:op,version:await version(id)});await replay(user.cookie());
  }
  await guest.request(login,{email:addr,password},401);
  await req(manage,{operation:"enable",version:await version(id)});
  await replay(user.cookie());
  for(let i=0;i<5;i++)await guest.request(login,{email:addr,password:"invalid"},401);
  await guest.request(login,{email:addr,password},401);
  const locked=(await req(people+"?q=viewer%40example.org&tab=locked")).items.find(x=>x.id===id);
  assert(locked.temporary&&!locked.disabled);
  console.log("PASS P1.09/11 expired invite, reset code single use, password change, session replay, lockout");
  const alt=await create(B,"backup","Viewer"),route=people+"/"+alt.id;
  await req(route,{operation:"super",version:await version(alt.id)});
  await replay(alt.client.cookie());
  const key=await alt.client.login(address("backup"));
  assert(key);await alt.client.request("xml/"+hash);
  await req(route,{operation:"staff",grants:[],version:await version(alt.id)});
  await alt.client.request("xml/"+hash,null,401);
  await req(route,{operation:"super",version:await version(alt.id)});
  await alt.client.login(address("backup"),password,key);
  const altVersion=await version(alt.id),rootVersion=await version(root);
  const status=await Promise.all([req(route,{operation:"disable",version:altVersion},[200,401,409]),
    alt.client.request(people+"/"+root,{operation:"staff",grants:[],version:rootVersion},[200,401,409])]);
  assert.equal(status.filter(n=>n===200).length,1);
  const winner=status[0]===200?sa:alt.client;
  const active=(await winner.request(people)).items.filter(p=>p.superAdmin&&!p.disabled);
  assert.equal(active.length,1);assert(active[0].twoFactorEnabled);
  await winner.request(people+"/"+active[0].id,{operation:"staff",grants:[],version:active[0].adminVersion},403);
  const audit=await winner.request("v2/admin/audit-events");
  assert(!JSON.stringify(audit).includes(token));
  let rate;
  for(let i=0;i<31&&rate!==429;i++)rate=await guest.request(login,{email:addr,password:"invalid"},[401,429]);
  assert.equal(rate,429);
  console.log("PASS P1.05/12 Super Admin revocation, simultaneous disable/demote, request throttling");
}
(process.argv.includes("--final")?final():run()).catch(e=>{console.error(e.stack);process.exitCode=1});
