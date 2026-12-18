const assert=require("node:assert/strict"),{spawn}=require("node:child_process");
const {email,password}=require("./session.cjs");
function bootstrap(){
  return new Promise((resolve,reject)=>{
    const child=spawn("dotnet",["MTLInvoice.Web.dll","--bootstrap"]);
    let output="";
    for(const s of [child.stdout,child.stderr])s.on("data",d=>output+=d);
    child.once("error",reject);
    child.once("close",code=>{assert(!output.includes(password));resolve(code)});
    child.stdin.end(email+"\n"+password+"\n");
  });
}
(async()=>{
  assert.deepEqual((await Promise.all([bootstrap(),bootstrap()])).sort(),[0,3]);
  assert.equal(await bootstrap(),3);
  console.log("PASS P1.01 concurrent + repeated bootstrap");
})().catch(e=>{console.error(e.stack);process.exitCode=1});
