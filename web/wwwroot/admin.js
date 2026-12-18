"use strict";
const governance=(()=>{
  const titles={disable:"Khóa tài khoản",enable:"Mở khóa",revoke:"Thu hồi mọi phiên",admin:"Chuyển thành Admin",super:"Cấp quyền Super Admin",staff:"Chuyển thành nhân viên",assign:"Sửa phân công"};
  const labels={all:"Tất cả",managers:"Quản trị viên",staff:"Nhân viên",locked:"Đã khóa"};
  const why={onboard:"Tiếp nhận nhân sự",rotate:"Thay đổi nhiệm vụ",leave:"Ngừng công tác",security:"Bảo vệ tài khoản",mailbox:"Thay kết nối",review:"Rà soát phân quyền"};
  const companyName=id=>me.companies.find(c=>c.id===id)?.shortName||"Chưa xác định";
  const title=role=>role==="Admin"?"Admin công ty P5":roles[role];
  function proof(reason="review"){
    return optionsField("reason","Lý do",why,reason)+field("confirmCode","Mã xác thực của bạn","","inputmode=numeric autocomplete=one-time-code pattern=[0-9]{6} maxlength=6");
  }
  function tabs(counts){
    $("userTabs").innerHTML=Object.entries(labels).map(([id,label],i)=>
      `<button type="button" data-act="p6:tab:${id}" aria-pressed="${id===governance.tab}">${icon(["users","shield","bank","lock"][i])}<span>${label}</span><b>${counts[i]}</b></button>`).join("");
  }
  function steps(active){
    return `<div class="setup">${["Hồ sơ","Hộp thư","Nhân viên"].map((x,i)=>`<span class="${active===i+1?"on":""}">${i+1} · ${x}</span>`).join("")}</div>`;
  }
  const protectedUser=r=>r.superAdmin&&!me.permissions.superAccounts;
  function user(r,person){
    const employee=r.systemRole==="None",locked=r.disabled||r.temporary;
    return [person,employee?badge("Nhân viên")+`<small>${esc([...new Set(r.grants.map(g=>title(g.role)))].join(", "))}</small>`:badge(roles[r.systemRole],r.superAdmin?"highest":""),
      employee?r.grants.length===1?esc(companyName(r.grants[0].companyId)):r.grants.length+" công ty":"Toàn hệ thống",
      esc(r.createdBy||"Chưa xác định"),badge(r.disabled?"Đã khóa":r.temporary?"Tạm khóa":"Hoạt động",locked?"pending":"ok"),
      button("p6:view:"+r.id,protectedUser(r)?"Được bảo vệ":r.id===me.id?"Bạn":"Quản lý",protectedUser(r)?"lock":"next","link")];
  }
  function changes(r){
    return (r.before||r.after?`<small>${esc(r.before||"—")} → ${esc(r.after||"—")}</small>`:"")+(r.reason?`<small>${esc(r.reason)}</small>`:"");
  }
  const linkLabel=r=>r.deliveredAt?"Tạo lại liên kết":"Tạo liên kết";
  function offer(r,scoped=false){
    const actions=button("p6:link:"+r.id,linkLabel(r),"","link")+
      button((scoped?"cancel:":"p6:cancel:")+r.id,"Hủy lời mời","","link danger");
    return [`<b>${esc(r.email)}</b>`,roles[r.role]||"Nhân viên",badge(r.deliveredAt?"Đã cấp liên kết":"Chưa cấp liên kết","pending"),date(r.expires),
      `<div class="row">${actions}</div>`];
  }
  function receipt(r,title="Đã tạo lời mời"){
    if(!/^[A-Za-z0-9_-]{43}$/.test(r.token||""))throw Error("Chưa có liên kết. Hãy kiểm tra mục Lời mời và phiên bản máy chủ.");
    const url=location.origin+"/#invite="+r.token;
    const local=["localhost","127.0.0.1","[::1]"].includes(location.hostname);
    dialog(title,`<p>Gửi riêng liên kết này cho <strong>${esc(r.email)}</strong>. Hệ thống chưa gửi email tự động.</p>
      <label>Liên kết nhận lời mời<input id="invitationLink" readonly autocomplete="off" spellcheck="false" value="${esc(url)}"></label>
      <p>Dùng một lần, hết hạn lúc ${date(r.expires)}. Hãy sao chép trước khi đóng cửa sổ này.</p>
      ${local?'<p class="info">Liên kết chỉ mở được trên máy này. Hãy dùng cửa sổ ẩn danh để thử với tài khoản mới.</p>':""}
      <p role="status" id="copyStatus"></p><div class="row inviteButtons">${button("close","Đóng")}${button("p6:copy","Sao chép liên kết","","primary")}</div>`);
    $("invitationLink").onclick=e=>e.target.select();
  }
  async function copyLink(){
    const field=$("invitationLink"),status=$("copyStatus");
    field.focus();field.select();
    try{
      await navigator.clipboard.writeText(field.value);
      status.textContent="Đã sao chép liên kết.";
    }catch{
      status.textContent="Đã chọn liên kết. Nhấn Ctrl+C hoặc chọn Sao chép trên thiết bị của bạn.";
    }
  }
  function issueLink(r){
    const path=view==="offers"?"/admin/offers":scope()+"/invitations";
    dialog(linkLabel(r),`<p>Người nhận <strong>${esc(r.email)}</strong></p>
      <p>${r.deliveredAt?"Liên kết cũ sẽ hết hiệu lực ngay. ":""}Hạn nhận lời mời vẫn là ${date(r.expires)}.</p>`+proof("onboard"),
      linkLabel(r),async (_,form)=>{
        const result=await api(path+"/"+r.id+"/link",{previousIssuedAt:r.deliveredAt});
        if(!form.isConnected)return;
        receipt(result,"Liên kết nhận lời mời");
        await list();
      });
  }
  function assignments(grants=[]){
    return `<div id="grantList"><strong>Phân công theo công ty</strong>${me.companies.map(c=>optionsField("co-"+c.id,esc(c.shortName+" · "+c.taxId),{"":"Không phân công",Accountant:roles.Accountant,Viewer:roles.Viewer},grants.find(g=>g.companyId===c.id)?.role)).join("")||"<p>Chưa có công ty.</p>"}</div>`;
  }
  function selected(values){
    return Object.entries(values).filter(([k,v])=>k.startsWith("co-")&&v).map(([k,role])=>({role,companyId:k.slice(3)}));
  }
  function inviteUser(){
    dialog("Thêm người dùng",field("name","Họ tên","","maxlength=100")+field("email","Email đăng nhập","","type=email maxlength=254")+
      optionsField("role","Loại tài khoản",{None:"Nhân viên",Admin:"Admin · Toàn hệ thống"},company?"None":"Admin")+
      assignments()+'<p class="info" id="allAccess">Admin quản lý mọi công ty hiện tại và tương lai, kể cả tài khoản Admin khác. Yêu cầu xác thực hai bước.</p>'+proof("onboard"),
      "Tạo lời mời",async (d,form)=>{
        const grants=d.role==="Admin"?[]:selected(d);
        if(d.role==="None"&&!grants.length)throw Error("Hãy chọn công ty và vai trò.");
        const result=await api("/admin/offers",{name:d.name,email:d.email,role:d.role,grants,issueLink:true});
        if(form.isConnected)receipt(result);
      });
    const selector=$("edit").elements.role;
    selector.onchange=()=>{$("grantList").hidden=selector.value==="Admin";$("allAccess").hidden=selector.value!=="Admin"};
    selector.onchange();
  }
  function detail(r){
    const self=r.id===me.id,staff=r.systemRole==="None";
    const links=r.grants.map(g=>`<div class="row spread"><span>${esc(companyName(g.companyId))}</span>${badge(title(g.role))}</div>`).join("");
    const commands=[r.disabled||r.temporary?"enable":"disable","revoke"];
    if(!r.disabled){
      commands.push(staff?"assign":"staff");
      if(r.systemRole!=="Admin")commands.push("admin");
      if(me.permissions.superAccounts&&!r.superAdmin)commands.push("super");
    }
    dialog("Chi tiết người dùng",`<div class="row">${avatar(r.fullName)}<div><b>${esc(r.fullName)}</b><small>${esc(r.email)}</small></div></div>
      <div>${badge(staff?"Nhân viên":roles[r.systemRole])} ${badge(r.twoFactorEnabled?"Đã bật MFA":"Chưa bật MFA",r.twoFactorEnabled?"ok":"pending")}</div>
      <div>Người tạo · ${esc(r.createdBy||"Chưa xác định")}<small>${r.createdAt?date(r.createdAt):""}</small></div>
      ${staff?links||"<p>Chưa được phân công</p>":"<strong>Toàn hệ thống</strong>"}
      ${button("p6:audit:"+r.id,"Nhật ký người này","journal")}
      ${protectedUser(r)?'<p class="info">Được bảo vệ · Chỉ Super Admin khác có thể thay đổi tài khoản này.</p>':self?'<p class="info">Tài khoản của bạn. Không thể tự thay đổi quyền hoặc trạng thái.</p>':commands.map(op=>button("p6:change:"+r.id+":"+op,titles[op],"",op==="disable"?"danger":"")).join("")}`);
    box.classList.add("drawer");
  }
  function modify(row,operation){
    const assigning=operation==="assign",staff=operation==="staff";
    const note=staff?"Xóa quyền hệ thống. Chọn lại từng công ty cần giữ, mặc định không có quyền.":assigning?"Danh sách dưới đây thay thế tất cả phân công, kể cả Admin công ty P5.":(operation==="admin"||operation==="super")?"Có quyền trên toàn hệ thống. Các phân công cũ sẽ kết thúc.":"";
    dialog(titles[operation],`<strong>${esc(row.email)}</strong><p>${note} Các phiên và báo cáo cũ sẽ hết hiệu lực. Lời mời liên quan và yêu cầu quét thủ công đang chờ sẽ bị hủy.</p>`+
      (assigning||staff?assignments(assigning?row.grants:[]):"")+proof(operation==="disable"?"leave":"review"),"Xác nhận",async d=>{
        await api("/admin/users/"+row.id,{operation,version:row.adminVersion,grants:selected(d)});
        closeBox();await list();notify("Đã cập nhật tài khoản.");
      });
  }
  function bundle(){
    dialog("Xuất nhiều công ty","<p>Mỗi công ty và loại tiền giữ sổ Excel riêng trong gói ZIP. Chọn tối đa 30 công ty. Công ty chưa có hóa đơn sẽ được bỏ qua.</p>"+
      me.companies.map(c=>`<label class="check"><input type="checkbox" name="${c.id}">${esc(c.shortName)} · ${esc(c.taxId)}</label>`).join(""),
      "Tạo gói ZIP",async (d,f)=>{
        const ids=Object.keys(d),jobs=[];
        if(!ids.length||ids.length>30)throw Error("Chọn từ 1 đến 30 công ty.");
        for(const id of ids){
          if(!f.isConnected)return;
          const base="/companies/"+id;
          const snapshot=await api(base+"/invoices");
          if(snapshot.total)jobs.push((await api(base+"/exports",{scope:"company",stamp:snapshot.stamp})).id);
        }
        if(!jobs.length)throw Error("Chưa có hóa đơn trong các công ty đã chọn.");
        if(!f.isConnected)return;
        const res=await fetch("/api/v2/admin/company-reports",{method:"POST",headers:{"X-CSRF":(await api("/auth/csrf")).token,"Content-Type":"application/json"},body:JSON.stringify(jobs)});
        if(!res.ok)throw Error("Không thể đóng gói. Kiểm tra quyền hoặc giảm số công ty.");
        const a=document.createElement("a");a.href=URL.createObjectURL(await res.blob());a.download="MTL-Invoice.zip";a.click();setTimeout(()=>URL.revokeObjectURL(a.href),60000);
        closeBox();notify("Đã xuất "+jobs.length+" công ty.");
      });
  }
  async function action(raw){
    const [,cmd,id,operation]=raw.split(":"),r=rows.find(u=>u.id===id);
    switch(cmd){
      case "tab":governance.tab=id;page=1;return list();
      case "new":return inviteUser();
      case "copy":return copyLink();
      case "link":return issueLink(r);
      case "view":return detail(r);
      case "change":return modify(r,operation);
      case "audit":await show("log");return workspace.action("ws:by:"+id);
      case "bundle":return bundle();
      case "connect":{
        const data=await api("/admin/mailboxes?q="+encodeURIComponent(r.taxId));
        const co=data.items.find(m=>m.companyId===id);
        if(!co)throw Error("Hãy tải lại hồ sơ công ty.");
        if(co.current)return show("mailboxes",{term:r.taxId});
        return configure(co,true);
      }
      case "cancel":return ask("Hủy lời mời",r.email,"Xác nhận",()=>api("/admin/offers/"+r.id,{},"DELETE"));
    }
  }
  return {tab:"all",action,proof,changes,steps,tabs,user,offer,receipt};
})();
