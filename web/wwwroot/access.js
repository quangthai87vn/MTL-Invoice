"use strict";
const $=id=>document.getElementById(id), box=$("box");
const esc=value=>String(value??"").replace(/[&<>"']/g,c=>({"&":"&amp;","<":"&lt;",">":"&gt;",'"':"&quot;","'":"&#39;"}[c]));
const paths={
  history:"M4 4v6h6M4 10a8.5 8.5 0 1 1 1 7M12 8v5l3 2",
  archive:"M3 4h18v5H3zM5 9v11h14V9M10 13h4",
  alert:"M12 3 2 20h20zM12 9v4m0 3v.3",
  journal:"M5 3h14v18H5zM9 8h6M9 12h6M9 16h4",
  system:"M3 4h18v16H3zM6 9l3 3-3 3M12 15h5",
  controls:"M4 6h6m4 0h6M4 12h10m4 0h2M4 18h2m4 0h10M14 6a2 2 0 1 1-4 0 2 2 0 0 1 4 0M18 12a2 2 0 1 1-4 0 2 2 0 0 1 4 0M10 18a2 2 0 1 1-4 0 2 2 0 0 1 4 0",
  invite:"M9 4a4 4 0 1 0 0 8 4 4 0 0 0 0-8M2 21v-2a5 5 0 0 1 5-5h4q4 0 4 6M19 7v6m-3-3h6",
  home:"M3 3h7v8H3zM14 3h7v5h-7zM3 15h7v6H3zM14 12h7v9h-7z",
  excel:"M14 2H5v20h14V7zM14 2v6h5M9 11l6 7m0-7-6 7",
  filter:"M3 5h18M6 12h12m-9 7h6",
  download:"M12 3v12m-5-5 5 5 5-5M4 15v5h16v-5",
  cash:"M2 5h20v14H2zM15 12a3 3 0 1 0-6 0 3 3 0 0 0 6 0M5 12h.5M18 12h.5",
  percent:"M5 19 19 5M9 7a2 2 0 1 0-4 0 2 2 0 0 0 4 0M19 17a2 2 0 1 0-4 0 2 2 0 0 0 4 0",
  wallet:"M21 8H4a2 2 0 0 1 0-4h13v4M2 6v13a2 2 0 0 0 2 2h17V8M21 12h-6v5h6",
  refresh:"M20 10a8 8 0 1 0-1 7M20 4v6h-6",
  bank:"M4 21V4h11v17M2 21h20M8 8h3M8 12h3M8 16h3M15 9h5v12",
  users:"M15 21v-2a5 5 0 0 0-5-5H7a5 5 0 0 0-5 5v2M12 7a4 4 0 1 1-8 0 4 4 0 1 1 8 0M16 3a4 4 0 0 1 0 8m1 3a5 5 0 0 1 5 5v2",
  shield:"M12 3 4 6v6q0 6 8 10 8-4 8-10V6zM8 12l2.5 2.5 4.5-5",
  bill:"M5 3h14v18l-3-2-4 2-4-2-3 2zM9 8h6M9 12h6M9 16h4",
  clock:"M12 3a9 9 0 1 0 9 9 9 9 0 0 0-9-9M12 7v5l3 2",
  menu:"M3 5h18v14H3zM9 5v14",down:"M6 9l6 6 6-6",next:"M9 6l6 6-6 6",
  moon:"M20.7 14a9 9 0 0 1-11-11A9.1 9.1 0 1 0 20.7 14",
  sun:"M16 12a4 4 0 1 1-8 0 4 4 0 1 1 8 0M12 2v2m0 16v2M2 12h2m16 0h2M5 5l2 2m10 10 2 2M5 19l2-2M17 7l2-2",
  plus:"M4 12h16M12 4v16",x:"M6 6l12 12M18 6 6 18",search:"M18 10a8 8 0 1 1-16 0 8 8 0 1 1 16 0M16 16l6 6",
  logout:"M10 4H4v16h6m5-13 5 5-5 5M9 12h11",mail:"M3 5h18v14H3zM3 6l9 7 9-7",
  lock:"M5 10h14v11H5zM8 10V7a4 4 0 0 1 8 0v3m-4 4v3"
};
const icon=k=>k?`<svg aria-hidden="true" viewBox="0 0 24 24"><path d="${paths[k]}"/></svg>`:"";
const button=(act,text,key="",cls="")=>`<button type="button" data-act="${act}" class="${cls}">${icon(key)}${text}</button>`;
const tool=(act,key,label)=>`<button type="button" data-act="${act}" class="icon" aria-label="${label}" title="${label}">${icon(key)}</button>`;
const field=(id,label,value="",attrs="")=>`<label>${label}<input name="${id}" value="${esc(value)}" required ${attrs}></label>`;
const badge=(text,cls="")=>`<span class="badge ${cls}">${esc(text)}</span>`;
const avatar=name=>`<span class="avatar">${esc(name.split(/\s+/).slice(-2).map(x=>x[0]).join("").toUpperCase())}</span>`;
const date=d=>new Date(d).toLocaleString("vi-VN",{timeZone:"Asia/Ho_Chi_Minh"});
const roles={SuperAdmin:"Super Admin",Admin:"Admin",Accountant:"Kế toán",Viewer:"Chỉ xem"};
const intakeViews=["mailboxes","runs","history","quarantine"];
const sections={
  home:["Tổng quan","home"],
  invoices:["Hóa đơn đầu vào","bill"],tasks:["Thư cần xử lý","mail"],
  mailboxes:["Cấu hình email","controls"],runs:["Lịch sử quét","clock"],history:["Nhập lịch sử","history"],quarantine:["Cách ly XML","alert"],
  companies:["Công ty","bank"],members:["Nhân viên công ty","users"],roles:["Phân quyền","shield"],
  audit:["Nhật ký hoạt động","journal"],accounts:["Người dùng","users"],offers:["Lời mời đang chờ","invite"],log:["Nhật ký hệ thống","system"]
};
let me, company, view="invoices",page=1,q="",rows=[],requestId=0,controller,noticeTimer,searchDelay;
function readInvite(){
  if(!location.hash.startsWith("#invite="))return "";
  const token=location.hash.slice(8);
  history.replaceState(null,"",location.pathname);
  return token;
}
let invite=readInvite();
window.addEventListener("hashchange",()=>{
  const token=readInvite();
  if(token){invite=token;join()}
});
const manager=()=>me.systemAdmin||company?.role==="Admin";
const scope=()=>"/companies/"+company.id;
const companyKey=()=>"mtl.company."+me.id;
const role=()=>me.systemAdmin?me.systemRole:company?.role;
const isDark=()=>document.documentElement.classList.contains("dark");
document.documentElement.classList.toggle("dark",localStorage.getItem("mtl.theme")==="dark");
function notify(message){
  clearTimeout(noticeTimer);
  $("notice").textContent=message;$("notice").hidden=false;
  noticeTimer=setTimeout(()=>$("notice").hidden=true,4000);
}
function closeBox(){
  box.close();box.classList.remove("drawer");box.replaceChildren();
}
box.addEventListener("cancel",e=>{e.preventDefault();closeBox()});
let menuScroll=0;
function clearScope(){
  menuScroll=$("side").querySelector("nav")?.scrollTop??menuScroll;
  books.reset();workspace.reset();
  closeBox();clearTimeout(searchDelay);controller?.abort();requestId++;rows=[];page=1;q="";
  $("content").replaceChildren();$("side").replaceChildren();$("top").replaceChildren();
  $("notice").hidden=true;menuOpen(false);
}
function loginPage(){
  clearScope();menuScroll=0;me=company=null;view="invoices";
  $("shell").hidden=true;$("login").hidden=false;
  $("signinNote").hidden=true;$("signinNote").textContent="";
  $("signin").reset();$("mfa").hidden=true;$("code").required=false;
  $("enroll").textContent="";$("signinError").hidden=true;
}
async function api(path,body,method=body?"POST":"GET",signal){
  const headers={};
  if(method!=="GET"&&$("edit")?.elements.confirmCode){
    headers["X-Confirm-Code"]=$("edit").elements.confirmCode.value;
    headers["X-Reason"]=$("edit").elements.reason.value;
    if(body){const {confirmCode,reason,...safe}=body;body=safe}
  }
  if(method!=="GET"){
    headers["Content-Type"]="application/json";
    headers["X-CSRF"]=(await api("/auth/csrf")).token;
  }
  const response=await fetch("/api/v2"+path,{method,headers,body:body?JSON.stringify(body):undefined,signal});
  const data=await response.json().catch(()=>null);
  if(response.ok)return data;
  if(response.status===401&&me){loginPage();throw Error("Phiên đã hết hạn. Hãy đăng nhập lại.")}
  throw Object.assign(Error(typeof data==="string"?data:({
    401:"Email, mật khẩu hoặc mã xác thực chưa đúng. Kiểm tra lại hoặc thử sau.",
    403:"Quyền hoặc mã xác thực không hợp lệ.",409:"Dữ liệu đã thay đổi. Đóng biểu mẫu và tải lại.",404:"Không còn quyền truy cập mục này.",
    429:"Đã thử quá nhiều lần. Vui lòng chờ một phút."
  })[response.status]||"Không thể hoàn tất. Vui lòng thử lại."),{status:response.status});
}
function dialog(title,html,submit,save,wide=false){
  closeBox();
  box.classList.toggle("wide",wide);
  box.innerHTML=`<form id="edit"><div class="row spread bar"><h2 id="boxTitle">${esc(title)}</h2>${tool("close","x","Đóng")}</div>
    <div class="body">${html}<p class="error" role="alert" hidden></p></div>
    ${submit?`<footer>${button("close","Hủy")}<button type="submit" class="primary">${submit}</button></footer>`:""}</form>`;
  const form=$("edit");
  form.onsubmit=async e=>{
    e.preventDefault();if(!save)return;
    const btn=form.querySelector("[type=submit]");btn.disabled=true;
    try{await save(Object.fromEntries(new FormData(form)),form)}
    catch(err){
      if(!form.isConnected)return notify(err.message);
      const out=form.querySelector(".error");out.textContent=err.message;
      if(err.status===409)out.insertAdjacentHTML("beforeend",button("reloadScope","Tải lại dữ liệu","refresh","link"));out.hidden=false;out.scrollIntoView({block:"nearest"});
    }finally{btn.disabled=false}
  };
  box.showModal();
}
async function loadMe(preferred){
  const guard=++requestId;
  controller?.abort();controller=new AbortController();
  const data=await api("/me",null,"GET",controller.signal);
  if(guard!==requestId)return;
  clearScope();me=data;
  company=me.companies.find(c=>c.id===(preferred||localStorage.getItem(companyKey())))||me.companies[0];
  if(company)localStorage.setItem(companyKey(),company.id);
  else localStorage.removeItem(companyKey());
  $("login").hidden=true;$("shell").hidden=false;
  await show(view);
  if(invite)join();
}
const contextTitle=()=>me.systemAdmin&&["accounts","roles","offers","log","companies",...intakeViews].includes(view)?"Toàn hệ thống":(innerWidth>760?company?.name:company?.shortName)||"Chọn công ty";
function navigation(){
  const scroll=$("side").querySelector("nav")?.scrollTop??menuScroll;
  const nav=["companies",...(manager()?["members","roles","audit"]:[])];
  if(!company||!manager())nav.splice(1);
  if(me.systemAdmin)nav.push(...intakeViews,"accounts","log","roles","offers");
  if(!nav.includes(view)&&!(view==="invitations"&&nav.includes("members"))&&!(company&&(view==="home"||books.views.includes(view))))view="companies";
  const menu=k=>button("nav:"+k,sections[k][0],sections[k][1],k===(view==="offers"?"accounts":view==="invitations"||view==="members"?me.systemAdmin?"accounts":"members":view)?"active":"");
  $("side").innerHTML=`<div class="brand"><span class="logo">MTL</span><div>MTL Invoice<small>MỸ THO LAPTOP</small></div></div>
    <nav>${company?'<h3>Nghiệp vụ</h3>'+menu('home')+books.views.map(menu).join(""):""}<h3>Doanh nghiệp</h3>${nav.filter(k=>![...intakeViews,"accounts","log","offers",...(me.systemAdmin?["members","roles","audit"]:[])].includes(k)).map(menu).join("")}
    ${me.systemAdmin?`<h3>Đồng bộ</h3>${intakeViews.map(menu).join("")}<h3>Hệ thống</h3>${menu("accounts")}${menu("roles")}${menu("log")}
      <a href="/legacy.html" id="legacy">${icon("archive")}Kho cũ · Theo hộp thư</a>`:""}</nav>
    <div class="bottom">${button("join","Nhận lời mời","invite")}${button("logout","Đăng xuất","logout")}</div>`;
  $("top").innerHTML=`${tool("menu","menu","Ẩn hoặc hiện menu")}
    <button class="company" data-act="choose">${icon("bank")}<span>${esc(contextTitle())}</span>${icon("down")}</button>
    ${tool("theme",isDark()?"sun":"moon","Đổi sáng, tối")}
    <button class="profile" data-act="profile" aria-label="Tài khoản">${avatar(me.fullName)}<span>${esc(me.fullName)}<small>${roles[role()]||"Chưa phân công"}</small></span>${icon("down")}</button>`;
  for(const item of $("side").querySelectorAll("button,a")){
    item.title=item.textContent.trim();item.setAttribute("aria-label",item.title);
    if(item.classList.contains("active"))item.setAttribute("aria-current","page");
  }
  $("side").querySelector("nav").scrollTop=scroll;
  menuOpen(false);
}
function menuOpen(open){
  document.body.classList.toggle("opened",open);
  document.querySelector("#shell main").inert=open;
  const trigger=$("top").querySelector('[data-act=menu]');
  trigger?.setAttribute("aria-expanded",String(innerWidth<=1020?open:!document.body.classList.contains("collapsed")));
  if(open)($("side").querySelector("button.active")||$("side").querySelector("button"))?.focus();
}
async function choose(id,next){
  clearScope();view=next||((books.views.includes(view)||view==="home")?view:"companies");
  $("content").innerHTML='<p role="status" class="empty">Đang kiểm tra quyền truy cập…</p>';
  try{await loadMe(id)}
  catch(e){
    if(e.name==="AbortError"||!me)return;
    $("content").innerHTML=`<div class="panel empty" role="alert">${esc(e.message)}${button("choose:"+id,"Thử lại")}${button("logout","Đăng xuất")}</div>`;
  }
}
function table(headers,body){
  return `<table class="${view}"><thead><tr>${headers.map(t=>`<th>${t}</th>`).join("")}</tr></thead>
    <tbody>${body.map(line=>`<tr>${line.map((col,i)=>`<td data-label="${headers[i]}">${col}</td>`).join("")}</tr>`).join("")}</tbody></table>`;
}
function describe(row){
  const id=row.userId||row.id,person=`<div class="row">${avatar(row.fullName||"")}<div><strong>${esc(row.fullName)}</strong><small>${esc(row.email)}</small></div></div>`;
  switch(view){
    case "companies":
      return [`<strong>${esc(row.name)}</strong><small>MST ${esc(row.taxId)}</small>`,esc(row.proposedEmail)+(me.systemAdmin?`<small>Tạo · ${esc(row.createdBy||"Chưa xác định")}<br>Sửa · ${esc(row.updatedBy||"Chưa xác định")}</small>`:""),
        badge(roles[row.role]),connectionBadge(row.status)+(me.systemAdmin?button("p6:connect:"+id,row.status==="Connected"?"Cấu hình":"Tiếp tục","", "link"):""),
        `<div class="row">${row.role==="Admin"||me.systemAdmin?button("edit:"+id,"Sửa","","link")+button("staff:"+id,"Nhân viên","","link"):""}
        ${company?.id===id?badge("Đang chọn","ok"):button("choose:"+id,"Chọn","","link")}</div>`];
    case "members":
      return [person,`<div>${badge(roles[row.role])}<br>${button("ws:links:"+id,"Xem theo công ty","","link")}</div>`,date(row.assignedAt),
        id===me.id||(!me.systemAdmin&&row.role==="Admin")?"":button("grant:"+id,"Phân quyền","","link")];
    case "accounts":return governance.user(row,person);
    case "offers":return governance.offer(row);
    case "invitations":return governance.offer(row,true);
    default:
      return [date(row.at),`<div>${esc(row.actor)}<small>${esc(workspace.sourceNames[row.source])}</small></div>`,`<strong>${esc(actionName(row.action))}</strong><small>${esc(row.action)}</small>${governance.changes(row)}`,
        `${esc(row.company||"Hệ thống")}<small title="${esc(row.targetId)}">${esc(row.target||(row.targetId?"ID "+row.targetId.slice(-8):""))}</small>`,
        badge(row.result<400?"Thành công":(row.result<500?"Từ chối ":"Lỗi ")+row.result,row.result<400?"ok":"pending")];
  }
}
function actionName(a){
  if(a.endsWith("/company-reports"))return "Xuất nhiều công ty";
  if(a.endsWith("/link"))return "Cấp liên kết mời";
  if(a.endsWith("/invitations/preview"))return "Kiểm tra lời mời";
  if(a.includes("/admin/offers"))return a.startsWith("DELETE")?"Hủy lời mời":"Mời tài khoản";
  if(a.includes("/exports/"))return "Tải báo cáo Excel";
  if(a.includes("/exports"))return "Xuất Excel";
  if(a.endsWith("/retry"))return "Quét lại hộp thư theo chính sách";
  if(a.includes("/review-tasks"))return "Xử lý thư";
  if(a.includes("/invoices/"))return a.endsWith("/xml")?"Tải XML gốc":"Đối soát hóa đơn";
  if(a.startsWith("Sync "))return a.endsWith("Done")?"Quét hộp thư hoàn tất":"Quét hộp thư gián đoạn";
  if(a.endsWith("/test"))return "Kiểm tra IMAP";
  if(a.endsWith("/history/map"))return "Xác nhận nguồn cũ";
  if(a.endsWith("/history/import"))return "Nhập lịch sử";
  if(a.endsWith("/mailboxes"))return "Xác nhận hộp thư";
  if(a.endsWith("/schedule"))return "Đổi lịch quét";
  if(a.endsWith(" mfa"))return "Yêu cầu mã xác thực";
  if(a.endsWith(" Accountant"))return a.includes("/members")?"Đặt vai trò Kế toán":a.includes("/accept")?"Nhận quyền Kế toán":"Mời Kế toán";
  if(a.endsWith(" Viewer"))return a.includes("/members")?"Đặt vai trò Chỉ xem":a.includes("/accept")?"Nhận quyền Chỉ xem":"Mời Chỉ xem";
  if(a.endsWith(" Admin"))return a.includes("/members")?"Đặt vai trò Admin":a.includes("/accept")?"Nhận quyền Admin":"Mời Admin";
  for(const [suffix,text] of Object.entries({" admin":"Cấp quyền Admin"," super":"Cấp quyền Super Admin"," staff":"Chuyển thành nhân viên"," assign":"Cập nhật phân công",disable:"Khóa tài khoản",enable:"Mở khóa",revoke:"Thu hồi phiên",promote:"Cấp quyền hệ thống",demote:"Gỡ quyền hệ thống","/auth/login":"Đăng nhập","/auth/logout":"Đăng xuất","/invitations/accept":"Nhận lời mời","/companies":"Tạo công ty","/scan":"Quét hộp thư","/excel":"Tải Excel","/export":"Xuất Excel","/auth/password":"Đổi mật khẩu","/auth/reset":"Khôi phục mật khẩu","--bootstrap":"Khởi tạo quản trị","--reset-code":"Cấp mã khôi phục"}))if(a.endsWith(suffix))return text;
  if(a.includes("/invitations"))return a.startsWith("DELETE")?"Hủy lời mời":"Tạo lời mời";
  if(a.includes("/members"))return a.startsWith("DELETE")?"Gỡ phân công":"Đổi vai trò";
  return a.startsWith("PATCH")?"Cập nhật hồ sơ":"Truy cập hệ thống";
}
const headers={
  companies:["Công ty / MST","Email dự kiến","Vai trò","Kết nối",""],
  members:["Nhân viên công ty","Vai trò","Ngày phân công",""],
  invitations:["Email","Vai trò","Trạng thái","Hết hạn",""],
  accounts:["Người dùng","Vai trò","Phạm vi","Người tạo","Trạng thái",""],
  offers:["Email","Vai trò","Trạng thái","Hết hạn",""],
  audit:["Thời gian","Người thực hiện","Thao tác","Phạm vi / đối tượng","Kết quả"]
};
async function list(){
  const ticket=++requestId;
  controller?.abort();controller=new AbortController();
  const path=({companies:"/companies",accounts:"/admin/users",offers:"/admin/offers",log:"/admin/audit-events"})[view]||
    scope()+"/"+(view==="audit"?"audit-events":view);
  const el=$("list");
  el.innerHTML='<p class="empty">Đang tải dữ liệu…</p>';
  try{
    const result=await api(path+"?"+new URLSearchParams({...workspace.parameters(),q,tab:view==="accounts"?governance.tab:""}),null,"GET",controller.signal);
    if(ticket!==requestId)return;
    rows=result.items;page=result.page;
    if(view==="accounts")governance.tabs(result.counts);
    const total=result.total,limit=result.pageSize;
    el.innerHTML=rows.length?table(headers[view]||headers.audit,rows.map(describe))+
      workspace.pager(result):
      `<div class="empty">${icon(sections[view]?.[1]||"mail")}<h2>${q||$("auditCriteria")?.textContent?"Không có kết quả":({companies:"Chưa có công ty",accounts:"Không có người dùng phù hợp",offers:"Không có lời mời đang chờ",members:"Chưa có thành viên",invitations:"Không có lời mời đang chờ"})[view]||"Chưa có hoạt động"}</h2>
       <p>${q?"Thử tên hoặc email khác.":view==="companies"?(me.systemAdmin?"Tạo hồ sơ đầu tiên để phân công người dùng.":"Nhận lời mời để tham gia công ty."):""}</p>
       ${view==="companies"&&!q?button(me.systemAdmin?"new":"join",me.systemAdmin?"Thêm công ty":"Nhận lời mời","plus"):""}</div>`;
    workspace.bindPager();
  }catch(err){if(ticket===requestId)workspace.fail(el,err)}
}
async function show(section,initial){
  clearScope();view=section;window.scrollTo(0,0);
  navigation();
  if(view==="home")return workspace.home();
  if(intakeViews.includes(view))return intakePage(initial);
  if(books.views.includes(view))return books.open(initial);
  const title=sections[view]?.[0]||"Lời mời";
  let actions="",hint=company?.name||"",extra="";
  if(view==="companies"){
    hint=manager()?"Quản lý hồ sơ và phân công theo từng doanh nghiệp.":"Các công ty bạn được phân công.";
    if(me.systemAdmin)actions=(company?button("p6:bundle","Xuất nhiều công ty","excel"):"")+button("new","Thêm công ty","plus","primary");
  }
  if(view==="members"||view==="invitations")
    actions=button(view==="members"?"nav:invitations":"nav:members",view==="members"?"Lời mời":"Thành viên")+button("invite","Mời người dùng","plus","primary");
  if(me.systemAdmin&&["accounts","roles","offers","log"].includes(view))hint="Toàn hệ thống";
  if(view==="accounts"){
    governance.tab=initial?.tab||"all";
    actions=button("nav:offers","Lời mời","mail")+button("p6:new","Thêm người dùng","plus","primary");
    extra='<div id="userTabs"></div>';
  }
  if(view==="offers")actions=button("nav:accounts","Người dùng","users");
  if(view==="members"&&me.systemAdmin){
    extra=governance.steps(3);
    actions=button("nav:accounts","Phân công người đã có tài khoản","users")+actions;
  }
  if(view==="audit"||view==="log"){
    actions=button("ws:retry","Làm mới","refresh")+button("ws:audit","Bộ lọc","filter","primary");
    extra='<div class="row wrap spread" id="auditCriteria"></div>';
  }
  if(view==="roles")actions=button(me.systemAdmin?"nav:accounts":"nav:members","Quản lý người dùng","users","primary");
  $("content").innerHTML=`<div class="head"><div><h1>${title}</h1><p>${esc(hint)}</p></div><div class="row wrap">${actions}</div></div>${extra}
    <section class="panel">${["companies","members","accounts"].includes(view)?
    `<div class="tools">${icon("search")}<input id="q" aria-label="Tìm kiếm" type="search" placeholder="${view==="companies"?"Tìm công ty, MST, email…":view==="accounts"?"Tìm tên, email hoặc vai trò…":"Tìm tên hoặc email…"}"></div>`:""}<div id="list"></div></section>`;
  if(view==="roles"){
    $("list").innerHTML=workspace.permissions();
    return;
  }
  if($("q"))$("q").oninput=e=>{q=e.target.value.trim();page=1;clearTimeout(searchDelay);searchDelay=setTimeout(list,230)};
  await list();
}
const newPass=()=>field("password","Mật khẩu mới","","type=password autocomplete=new-password minlength=12 maxlength=256")+
  "<p>Ít nhất 12 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt.</p>";
const emailInput=()=>field("email","Email đăng nhập",me?.email||$("email").value,"type=email autocomplete=username maxlength=254"+(me?" readonly":""));
function roleInput(selected){
  return `<label>Vai trò trong công ty<select name="role">${["Accountant","Viewer"].map(k=>
    `<option value="${k}" ${selected===k?"selected":""}>${roles[k]}</option>`).join("")}</select></label>`;
}
function companyForm(row){
  dialog(row?"Chỉnh sửa hồ sơ":"Thêm công ty",
    (row?"":governance.steps(1))+field("name","Tên pháp lý",row?.name,"maxlength=160")+
    field("shortName","Tên hiển thị",row?.shortName,"maxlength=60")+
    field("taxId","Mã số thuế",row?.taxId,'pattern="[0-9]{10}(-[0-9]{3})?" placeholder="10 chữ số hoặc MST chi nhánh" '+(row?"readonly":""))+
    field("proposedEmail","Email dự kiến nhận hóa đơn",row?.proposedEmail,"type=email maxlength=254")+
    '<p class="info">Hồ sơ chờ xác nhận. Thông tin này chưa kết nối hộp thư.</p>',
    row?"Lưu thay đổi":"Tạo công ty",async data=>{
      if(row)data.adminVersion=row.adminVersion;
      const result=await api("/companies"+(row?"/"+row.id:""),data,row?"PATCH":"POST");
      await choose(result.id,"companies");if(!row&&company?.id===result.id)configure({...company,companyId:company.id,current:null},true);else notify("Đã lưu hồ sơ công ty.");
    });
}
function signinHint(message,email=""){
  loginPage();
  $("signinNote").textContent=message;$("signinNote").hidden=false;
  $("email").value=email;
  $(email?"password":"email").focus();
}
function join(){
  const initial=invite;invite="";
  dialog("Nhận lời mời",'<p>Dán liên kết do quản trị viên gửi để kiểm tra lời mời.</p>'+
    field("token","Mã mời hoặc liên kết",initial,"autocomplete=off spellcheck=false maxlength=2048"),
    "Tiếp tục",async (data,form)=>{
      const token=data.token.split("#invite=").pop().trim();
      if(/^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(token))
        throw Error("Bạn đã nhập ID lời mời. Hãy nhờ quản trị viên vào Người dùng → Lời mời → Tạo liên kết và gửi bạn liên kết đầy đủ.");
      if(!/^[A-Za-z0-9_-]{43}$/.test(token))throw Error("Hãy dán đầy đủ liên kết hoặc mã mời.");
      const info=await api("/invitations/preview",{token});
      if(!form.isConnected)return;
      if(me&&!info.matches){
        dialog("Đang đăng nhập tài khoản khác",`<p>Phiên hiện tại dùng <strong>${esc(me.email)}</strong>. Để giữ phiên này, hãy mở liên kết trong cửa sổ ẩn danh.</p>`,
          "Đăng xuất và tiếp tục",async()=>{
            await api("/auth/logout",{});loginPage();invite=token;join();
          });
        return;
      }
      if(info.existing&&!me){
        invite=token;
        signinHint("Bạn đã có tài khoản. Đăng nhập bằng email được mời để xác nhận phân công.");
        return;
      }
      const existing=info.existing;
      dialog("Nhận lời mời",`<p>${existing?"Bạn muốn nhận phân công cho tài khoản đang đăng nhập?":"Nhập đúng email được mời và đặt mật khẩu để tạo tài khoản."}</p>`+
        emailInput()+(info.needsName?field("fullName","Họ tên","","maxlength=100 autocomplete=name"):"")+(existing?"":newPass()),
        existing?"Nhận phân công":"Tạo tài khoản",async values=>{
          await api("/invitations/accept",{...values,token});
          signinHint(existing?"Đã nhận phân công. Đăng nhập lại để sử dụng quyền mới.":"Đã tạo tài khoản. Đăng nhập bằng mật khẩu vừa đặt.",values.email);
        });
    });
  if(initial)$("edit").requestSubmit();
}
function ask(title,message,submit,save){
  dialog(title,`<p>${esc(message)}</p>`,submit,async()=>{
    await save();closeBox();await loadMe();notify("Đã cập nhật.");
  });
}
async function action(value){
  const [act,id]=value.split(":"), row=rows.find(x=>(x.userId||x.id)===id);
  switch(act){
    case "p6":return governance.action(value);
    case "ws":return workspace.action(value);
    case "intake":return intakeAction(value);
    case "book":return books.action(value);
    case "nav":return show(id);
    case "menu":
      if(innerWidth>1020)document.body.classList.toggle("collapsed");
      menuOpen(innerWidth<=1020&&!document.body.classList.contains("opened"));return;
    case "theme":document.documentElement.classList.toggle("dark");localStorage.setItem("mtl.theme",isDark()?"dark":"light");navigation();return;
    case "reloadScope":return loadMe();
    case "close":return closeBox();
    case "logout":await api("/auth/logout",{});location.replace("/");return;
    case "join":return join();
    case "reset":return dialog("Khôi phục mật khẩu",'<p>Liên hệ quản trị viên hệ thống để nhận mã khôi phục riêng có hiệu lực 30 phút.</p>'+
      emailInput()+field("token","Mã khôi phục","","autocomplete=off")+newPass(),"Đặt lại mật khẩu",async data=>{
        await api("/auth/reset",data);closeBox();notify("Đã đặt lại mật khẩu. Hãy đăng nhập.");
      });
    case "profile":return dialog(me.fullName,`<p>${esc(me.email)}</p>${badge(roles[role()]||"Chưa có công ty")}${button("password","Đổi mật khẩu","lock")}${button("logout","Đăng xuất","logout")}`);
    case "password":return dialog("Đổi mật khẩu",field("current","Mật khẩu hiện tại","","type=password autocomplete=current-password")+newPass()+
      '<p>Đổi mật khẩu sẽ đăng xuất trên mọi thiết bị.</p>',"Đổi mật khẩu",async data=>{
        await api("/auth/password",data);location.replace("/");
      });
    case "choose":
      if(id)return choose(id);
      return dialog("Chọn công ty",me.companies.map(co=>button("choose:"+co.id,
        `<span>${esc(co.name)}<small>${roles[co.role]} · ${esc(co.taxId)}</small></span>`,"bank","choice"+(co.id===company?.id?" selected":""))).join("")||"<p>Chưa có công ty.</p>");
    case "staff":return choose(id,"members");
    case "new":case "edit":return companyForm(row);
    case "invite":return dialog("Mời người dùng",`<p>${esc(company.name)}</p>`+field("email","Email người nhận","","type=email maxlength=254")+roleInput()+governance.proof("onboard"),
      "Tạo lời mời",async (data,form)=>{
        const result=await api(scope()+"/invitations",{...data,issueLink:true});
        if(!form.isConnected)return;
        governance.receipt(result);
        if(view==="invitations")await list();
      });
    case "cancel":return ask("Hủy lời mời",`Hủy lời mời của ${row.email} tại ${company.name}?`,"Hủy lời mời",()=>api(scope()+"/invitations/"+id,{},"DELETE"));
    case "grant":return dialog("Phân quyền",`<strong>${esc(row.fullName)}</strong><p>${esc(row.email)} · ${esc(company.name)}</p>`+roleInput(row.role)+governance.proof()+
      button("remove:"+id,"Gỡ khỏi công ty","","danger"),"Lưu phân quyền",async data=>{
        await api(scope()+"/members/"+id,{...data,version:row.version},"PUT");
        closeBox();await list();notify("Đã lưu phân quyền.");
      });
    case "remove":return dialog("Gỡ phân công",`<p>${esc(row.email)} · ${esc(company.name)}</p>`+governance.proof("leave"),"Gỡ phân công",async()=>{
      await api(scope()+"/members/"+id+"?version="+row.version,{},"DELETE");closeBox();await list();
    });
  }
}
document.addEventListener("click",e=>{
  const b=e.target.closest("[data-act]");
  if(b)action(b.dataset.act).catch(err=>{if(err.name!=="AbortError")notify(err.message)});
});
document.addEventListener("keydown",e=>{
  if(e.key==="Escape"&&document.body.classList.contains("opened")){
    menuOpen(false);$("top").querySelector("[data-act=menu]")?.focus();
  }
});
matchMedia("(max-width:1020px)").addEventListener("change",()=>menuOpen(false));
matchMedia("(max-width:760px)").addEventListener("change",()=>{
  const text=$("top").querySelector(".company span");
  if(text&&me)text.textContent=contextTitle();
});
$("signin").onsubmit=async e=>{
  e.preventDefault();
  const btn=e.submitter;btn.disabled=true;$("signinError").hidden=true;
  try{
    const res=await api("/auth/login",{email:$("email").value,password:$("password").value,code:$("code").value});
    if(res.mfa){
      $("code").required=true;$("mfa").hidden=false;
      $("enroll").hidden=!res.setup;
      $("enroll").textContent=res.setup?"Thêm khóa này vào ứng dụng xác thực theo thời gian và nhập mã xác nhận. "+res.setup:"";
      $("code").focus();return;
    }
    $("signin").reset();$("enroll").textContent="";
    await loadMe();
  }catch(err){$("signinError").textContent=err.message;$("signinError").hidden=false}
  finally{btn.disabled=false}
};
for(const key of ["email","password"])$(key).oninput=()=>{
  $("mfa").hidden=true;$("code").required=false;$("code").value="";$("enroll").textContent="";
};
async function recheck(){
  if(!me||document.hidden)return;
  const before=me,guard=requestId;
  try{
    const live=await api("/me");
    if(guard===requestId&&me===before && JSON.stringify(live)!==JSON.stringify(before)){
      clearScope();me=live;
      company=live.companies.find(x=>x.id===company?.id)||live.companies[0];
      if(company)localStorage.setItem(companyKey(),company.id);
      else localStorage.removeItem(companyKey());
      await show(view);notify("Quyền hoặc hồ sơ đã thay đổi.");
    }
  }catch(err){if(me)notify(err.message)}
}
document.addEventListener("visibilitychange",recheck);
setInterval(recheck,20000);
loadMe().catch(()=>{loginPage();if(invite)join()});
