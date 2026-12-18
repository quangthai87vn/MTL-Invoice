// Only for the isolated, synthetic Compose project.
const fs=require("node:fs"),crypto=require("node:crypto"),assert=require("node:assert/strict");
const email="root@example.org", password="Fixture-only-Password-321!";
const base="http://localhost:8080/api/";
const keyFile="/data/fixture-mfa";
function otp(secret){
  const bits=[...secret.toUpperCase()].map(c=>"ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".indexOf(c).toString(2).padStart(5,"0")).join("");
  const key=Buffer.from(bits.match(/.{8}/g).map(s=>parseInt(s,2)));
  const counter=Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(Math.floor(Date.now()/30000)));
  const signature=crypto.createHmac("sha1",key).update(counter).digest();
  return String((signature.readUInt32BE(signature[19]&15)&0x7fffffff)%1000000).padStart(6,"0");
}
function session(){
  const cookies=new Map();
  let csrf;
  const cookie=()=>[...cookies].map(([k,v])=>k+"="+v).join("; ");
  async function request(path,body,expected=200,method=body?"POST":"GET",token=csrf){
    const r=await fetch(base+path,{method,headers:{"Content-Type":"application/json","X-CSRF":token||"",Cookie:cookie()},
      body:body?JSON.stringify(body):undefined});
    for(const s of r.headers.getSetCookie()){
      const [name,value]=s.split(";")[0].split("=");
      cookies.set(name,value);
    }
    if(Array.isArray(expected)){
      assert(expected.includes(r.status),method+" "+path+" returned "+r.status);
      await r.arrayBuffer();
      return r.status;
    }
    assert.equal(r.status,expected,method+" "+path+" returned "+r.status+" expected "+expected);
    if(r.headers.get("content-type")?.includes("application/json"))return r.json();
    return Buffer.from(await r.arrayBuffer());
  }
  const refresh=async()=>{csrf=(await request("v2/auth/csrf")).token};
  async function login(address=email,secret=password,key){
    await refresh();
    const input={email:address,password:secret};
    const challenge=await request("v2/auth/login",input);
    if(challenge.mfa){
      if(address===email){
        if(challenge.setup)fs.writeFileSync(keyFile,challenge.setup,{mode:0o600});
        key=fs.readFileSync(keyFile,"utf8");
      }else key=challenge.setup||key;
      assert(key,"expected test authenticator");
      const result=await request("v2/auth/login",{...input,code:otp(key)});
      assert.equal(result.mfa,false);
    }
    await refresh();
    return key;
  }
  return {request,login,refresh,cookie};
}
async function browserLogin(page,address=email,key=fs.readFileSync(keyFile,"utf8")){
  await page.goto("http://localhost:8080/");
  await page.fill("#email",address);
  await page.fill("#password",password);
  await page.click("#signin button[type=submit]");
  if(key){
    await page.fill("#code",otp(key));
    await page.click("#signin button[type=submit]");
  }
  await page.locator("#shell").waitFor();
}
module.exports={session,browserLogin,email,password,base,otp};
