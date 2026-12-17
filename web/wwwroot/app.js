"use strict";
const $=id=>document.getElementById(id), $$=s=>document.querySelector(s);
const toast=$$(".toast"), fmt=n=>n==null?"—":Number(n).toLocaleString("vi-VN",{maximumFractionDigits:5});
const el=(tag,text,cls)=>{const node=document.createElement(tag);node.textContent=text??"";if(cls)node.className=cls;return node;};
let state,rev,tab="",page=1,filters={},serial=0,signed=false,noticeTimer,typing;
function notice(text){
  ($$("dialog[open]")||document.body).append(toast);toast.textContent=text;toast.hidden=false;
  clearTimeout(noticeTimer);noticeTimer=setTimeout(()=>toast.hidden=true,4500);
}
function loginScreen(){
  signed=false;state=null;rev=undefined;serial++;
  clearEdit();
  document.querySelectorAll("dialog[open]").forEach(d=>d.close());
  $("dashboard").hidden=true;$("login").hidden=false;$("password").value="";
  ["rows","boxes","goods","description"].forEach(id=>$(id).replaceChildren());
}
async function request(url,body,blob=false){
  const reply=await fetch("/api/"+url,body===undefined?{}:{method:"POST",headers:{"Content-Type":"application/json","X-MTL":"1"},body:JSON.stringify(body)});
  if(reply.status===401){loginScreen();throw new Error(url==="login"?"Mật khẩu không đúng.":"");}
  if(reply.status===429)throw new Error("Hãy đợi một phút rồi đăng nhập lại.");
  if(!reply.ok){const msg=await reply.json().catch(()=>null);throw new Error(typeof msg==="string"?msg:"Không hoàn tất yêu cầu. Kiểm tra lại dữ liệu.");}
  if(blob)return reply.blob();
  return reply.json().catch(()=>null);
}
window.addEventListener("unhandledrejection",e=>{e.preventDefault();if(e.reason?.message)notice(e.reason.message);});
$("signin").onsubmit=async e=>{
  e.preventDefault();await request("login",{password:$("password").value});$("password").value="";await refresh(true);
};
$("logout").onclick=async()=>{await request("logout",{});loginScreen();location.reload();};
const time=t=>new Date(t).toLocaleTimeString("vi-VN",{hour:"2-digit",minute:"2-digit"});
function source(){
  const id=$("account").value,box=state.accounts.find(a=>a.address===id);
  $("mail").textContent=fmt((box?box.report?.scanned:state.summary?.scanned)??0);
  const excel=box?box.report?.excel:state.summary?.excel;
  $("excelStats").textContent=excel?fmt(excel.count)+" hóa đơn · "+fmt(excel.itemCount)+" dòng hàng":"";
  const ready=box?box.excelReady:state.master;
  $("excel").classList.toggle("disabled",!ready);
  if(ready)$("excel").href="/api/excel?account="+encodeURIComponent(id);else $("excel").removeAttribute("href");
  $$("#excel span").textContent=box?"Excel riêng":"Excel tổng hợp";
}
async function refresh(force=false){
  const s=await request("state");
  state=s;signed=true;$("login").hidden=true;$("dashboard").hidden=false;
  $("scan").disabled=s.busy||!s.accounts.some(a=>a.enabled);
  $("status").textContent=s.busy?(s.progress||"Đang chuẩn bị…"):
    [s.progress,s.last?"Lượt gần nhất "+time(s.last):"",s.next?"Tự quét lúc "+time(s.next):s.automatic?"Tự quét mỗi "+s.minutes+" phút":"Đã tắt tự quét"].filter(Boolean).join("  ·  ");
  const errors=s.accounts.flatMap(a=>[a.issue,a.report?.excel?.warning].filter(Boolean).map(x=>a.address+" — "+x));
  if(s.summary?.excel?.warning)errors.push(s.summary.excel.warning);
  if(s.summary?.unreadable)errors.push(s.summary.unreadable+" thư thiếu ngày, quá lớn hoặc chưa đọc được.");
  $("issues").textContent=errors.join("\n");$("issues").hidden=!errors.length;
  if(force || rev!==s.revision){
    rev=s.revision;
    const before=$("account").value;
    $("account").replaceChildren(new Option("Tất cả hộp thư",""),...s.accounts.map(a=>new Option(a.address+(a.enabled?"":" · tạm dừng"),a.address)));
    if(s.accounts.some(a=>a.address===before))$("account").value=before;
    source();await search(false);
  }
  if($("config").open)renderBoxes();
}
const query=()=>({quick:$("quick").value.trim(),tab,page,filter:{...filters,account:$("account").value}});
async function search(reset=true){
  if(reset)page=1;
  const ticket=++serial,data=await request("search",query());
  if(ticket!==serial||!signed)return;
  const n=Object.keys(filters).length;
  $$("#filter span").textContent=n?"Bộ lọc ("+n+")":"Bộ lọc";
  $("reset").hidden=!n&&!$("quick").value;
  for(const id of ["saved","review","links"])$(id).textContent=fmt(data[id]);
  const empty=!state.accounts.length;
  $("empty").hidden=data.count>0;$("table").hidden=!data.count;
  $$("#empty h2").textContent=empty?"Kết nối hộp thư đầu tiên":state.busy?"Đang đồng bộ…":"Chưa có kết quả";
  $$("#empty p").textContent=empty?(state.suggestions.length?"Đã có sẵn "+state.suggestions.length+" địa chỉ. Chọn Kết nối và nhập mật khẩu ứng dụng cho từng hộp thư.":"Thêm tài khoản IMAP để tự động lấy XML và tạo Excel cho từng hộp thư."):"Kiểm tra trạng thái hộp thư hoặc thay đổi điều kiện lọc.";
  $("add").hidden=!empty;
  $("rows").replaceChildren();
  for(const row of data.items){
    const tr=el("tr"),name=el("td"),link=el("button",row.seller,"textlink");
    link.onclick=()=>detail(row);name.append(link,el("small",row.id?[row.taxId,row.series].filter(Boolean).join(" · "):row.detail));
    const from=el("td",row.sources);from.append(el("small",row.accounts));
    const file=el("td");
    if(row.id){const a=el("a","↓ XML","tag");a.href="/api/xml/"+row.id;file.append(a);}
    else{const b=el("button","Xem","tag warn");b.onclick=link.onclick;file.append(b);}
    tr.append(el("td",row.day),el("td",row.number),name,from,el("td",row.total==null?"—":fmt(row.total)+" đ","right"),file);
    $("rows").append(tr);
  }
  page=data.page;
  $("page").textContent=page+" / "+Math.max(1,Math.ceil(data.count/40));
  $("prev").disabled=page===1;$("next").disabled=page*40>=data.count;
  $("total").textContent=fmt(data.count)+" kết quả"+(data.bills?"  ·  "+fmt(data.amount)+" đ":"");
  $("export").disabled=!data.bills;
}
function detail(row){
  $("description").textContent=row.hint;
  $("goods").replaceChildren();
  for(const item of row.goods||[]){
    const tr=el("tr");
    for(const value of [item.name,fmt(item.quantity)+" "+item.unit,fmt(item.price),fmt(item.amount),item.tax])tr.append(el("td",value));
    $("goods").append(tr);
  }
  $$("#details table").hidden=!row.goods?.length;
  $("details").showModal();
}
$("prev").onclick=()=>{page--;search(false);};
$("next").onclick=()=>{page++;search(false);};
$("account").onchange=()=>{source();search();};
$("quick").oninput=()=>{clearTimeout(typing);typing=setTimeout(search,220);};
document.querySelectorAll("[data-tab]").forEach(b=>b.onclick=()=>{
  $$("#tabs .active").classList.remove("active");b.classList.add("active");tab=b.dataset.tab;search();
});
document.querySelectorAll(".close").forEach(b=>b.onclick=()=>b.closest("dialog").close());
$("filter").onclick=()=>{
  const form=$("advanced");form.reset();
  for(const [name,value] of Object.entries(filters)){const field=form.elements[name];if(field.type==="checkbox")field.checked=value;else field.value=value;}
  $("filters").showModal();
};
$("reset").onclick=()=>{filters={};$("quick").value="";search();};
$("advanced").onsubmit=e=>{
  e.preventDefault();const chosen={};
  for(const [key,raw] of new FormData(e.target)){
    const v=raw.trim();if(v)chosen[key]=key==="missingBuyerTax"?true:["minimum","maximum"].includes(key)?Number(v):v;
  }
  if(chosen.from>chosen.to||chosen.minimum>chosen.maximum)return notice("Kiểm tra lại khoảng ngày hoặc số tiền.");
  filters=chosen;$("filters").close();search();
};
$("export").onclick=async()=>{
  const blob=await request("export",query(),true),a=el("a");
  a.href=URL.createObjectURL(blob);a.download="Hoa-don-da-loc.xlsx";a.click();setTimeout(()=>URL.revokeObjectURL(a.href),5000);
};
$("scan").onclick=async()=>{$("scan").disabled=true;try{await request("scan",{});}finally{await refresh();}};
function clearEdit(){
  $("addForm").reset();$("addForm").elements.address.readOnly=false;
  $("addForm").elements.host.value=state?.hostHint||"";
  $("formTitle").textContent="Thêm hộp thư IMAP";$("cancelEdit").hidden=true;
}
function renderBoxes(){
  const list=$("boxes");list.replaceChildren();
  if(!state.accounts.length&&!state.suggestions.length)list.append(el("small","Chưa có tài khoản."));
  for(const address of state.suggestions){
    const row=el("div","","line"),connect=el("button","Kết nối","connect");
    connect.onclick=()=>{
      clearEdit();const form=$("addForm").elements;
      form.address.value=form.user.value=address;$("cancelEdit").hidden=false;
      (form.host.value?form.secret:form.host).focus();
    };
    row.append(el("strong",address),connect);list.append(row);
  }
  for(const acc of state.accounts){
    const row=el("div","","line"),edit=el("button","Sửa"),toggle=el("button",acc.enabled?"Tạm dừng":"Bật lại");
    edit.onclick=()=>{
      clearEdit();const form=$("addForm").elements;
      for(const key of ["address","host","user"])form[key].value=acc[key];
      form.address.readOnly=true;$("formTitle").textContent="Cập nhật hộp thư";$("cancelEdit").hidden=false;form.secret.focus();
    };
    toggle.onclick=async()=>{await request("switch",{address:acc.address,enabled:!acc.enabled});await refresh(true);};
    row.append(el("strong",acc.address),edit,toggle);list.append(row);
    if(acc.issue)list.append(el("small",acc.issue));
  }
}
$("setup").onclick=$("add").onclick=()=>{
  clearEdit();const f=$("schedule").elements;
  for(const key of ["from","minutes","portals"])f[key].value=state[key];
  f.automatic.checked=state.automatic;renderBoxes();$("config").showModal();
};
$("config").onclose=clearEdit;$("cancelEdit").onclick=clearEdit;
$("schedule").onsubmit=async e=>{
  e.preventDefault();const f=e.target.elements;
  await request("schedule",{from:f.from.value,minutes:Number(f.minutes.value),portals:f.portals.value,automatic:f.automatic.checked});
  await refresh(true);notice("Đã lưu lịch quét.");
};
$("addForm").onsubmit=async e=>{
  e.preventDefault();const f=e.target.elements;
  await request("accounts",{address:f.address.value.trim(),host:f.host.value.trim(),port:993,user:f.user.value.trim()||f.address.value.trim(),password:f.secret.value,enabled:true});
  clearEdit();await refresh(true);notice("Đã lưu hộp thư. Kiểm tra trạng thái sau khi quét.");
};
refresh(true);
setInterval(()=>{if(signed)refresh();},4000);
