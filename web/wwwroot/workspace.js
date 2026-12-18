"use strict";
const workspace=(()=>{
  const sourceNames={staff:"Nhân viên",system:"Hệ thống",anonymous:"Chưa đăng nhập"};
  const act=(cmd,label,key="",cls="")=>button("ws:"+cmd,label,key,cls);
  let size,criteria,overview;
  function reset(){size=20;criteria={};overview=null}
  function parameters(){return {page,pageSize:size,...criteria}}
  function pager(d){
    const start=(d.page-1)*d.pageSize;
    return `<div class="row wrap spread pages"><span>${start+1}–${Math.min(start+d.pageSize,d.total)} / ${d.total}</span>
      <div class="row wrap"><select id="pageSize" aria-label="Số dòng mỗi trang">${[10,20,25,50,100].map(n=>`<option value="${n}" ${size===n?"selected":""}>${n} dòng</option>`).join("")}</select>
      ${d.page>1?act("prev","Trang trước"):""}${start+d.pageSize<d.total?act("next","Trang sau"):""}</div></div>`;
  }
  function bindPager(){
    if($("pageSize"))$("pageSize").onchange=e=>{size=Number(e.target.value);page=1;reload()};
  }
  async function reload(){
    try{
      if(view==="home")return await home();
      if(intakeViews.includes(view))return await intakeList();
      await list();
    }catch(err){if(err.name!=="AbortError")notify(err.message)}
  }
  function fail(el,err){
    el.innerHTML=`<div class="empty" role="alert"><p>${esc(err.message)}</p>${act("retry","Tải lại","refresh")}</div>`;
    recheck();
  }
  async function home(){
    const ticket=++requestId;
    controller?.abort();controller=new AbortController();
    $("content").innerHTML=`<div class="head"><div><h1>Tổng quan</h1><p>${esc(company.name)} · Tất cả thời gian</p></div>
      <div class="row">${tool("ws:retry","refresh","Làm mới")}${button("nav:invoices","Mở danh sách","bill","primary")}</div></div>
      <div id="overview" aria-live="polite" aria-busy="true"><p class="panel empty">Đang tải tổng quan…</p></div>`;
    const el=$("overview");
    try{
      const d=await api(scope()+"/overview?"+new URLSearchParams(parameters()),null,"GET",controller.signal);
      if(ticket!==requestId)return;
      overview=d;page=d.companies.page;
      const options=d.totals.amounts.map(x=>`<option ${d.unit===x.currency?"selected":""}>${esc(x.currency)}</option>`).join("");
      const progress=Object.entries(books.reviews).map(([key,label])=>{
        const n=d.counts[key]||0;
        return `<button class="progress ${key}" data-act="ws:status:${key}"><span>${label}</span><b>${n} / ${d.totals.total}</b>
          <progress max="${d.totals.total||1}" value="${n}" aria-label="${label}"></progress></button>`;
      }).join("");
      const vendors=d.suppliers.map((v,i)=>act("vendor:"+i,
        `<span>${esc(v.seller||v.taxId)}<small>MST ${esc(v.taxId)} · ${v.count} hóa đơn</small></span><b>${money(v.gross)} ${d.unit==="VND"?"₫":esc(d.unit)}</b>`,"","vendorRow")).join("");
      const body=d.companies.items.map(x=>[
        `<div>${button("choose:"+x.id,esc(x.name),"","link")}<small>MST ${esc(x.taxId)}</small></div>`,
        badge(roles[x.role]),act("bills:"+x.id,x.bills+" hóa đơn","","link"),act("pending:"+x.id,x.pending+" thư","","link"),
        company.id===x.id?badge("Đang chọn","ok"):button("choose:"+x.id,"Chọn","","link")]);
      el.innerHTML=`${d.mailIssue?`<div class="alert row wrap spread" role="alert"><strong>Hộp thư gặp lỗi. Dữ liệu mới có thể chưa đầy đủ.</strong>
        ${me.superAdmin?act("issue","Kiểm tra hộp thư","mail"):"Hãy liên hệ quản trị viên hệ thống."}</div>`:""}
        <div id="metrics">${books.stats(d.totals,true)}</div>
        <div class="homeGrid">
          <section class="panel pad"><h2>Tiến độ đối soát</h2>${progress}
            ${button("nav:tasks",`<span>${d.pending} thư cần xử lý</span>${icon("next")}`,"mail","queueLink")}</section>
          <section class="panel pad"><div class="row spread wrap"><h2>Nhà cung cấp theo tổng thanh toán</h2>
            ${options?`<select id="unit" aria-label="Xếp hạng theo loại tiền">${options}</select>`:""}</div>
            ${vendors||'<p class="empty">Chưa có hóa đơn để xếp hạng.</p>'}</section>
        </div>
        <section class="panel" id="list"><h2 class="panelTitle">Công ty được phân công</h2>
        ${table(["Công ty","Vai trò","Hóa đơn","Thư chờ",""],body)}${pager(d.companies)}</section>`;
      if($("unit"))$("unit").onchange=e=>{criteria.currency=e.target.value;home()};
      bindPager();
    }catch(err){if(ticket===requestId)fail(el,err)}
    finally{el.removeAttribute("aria-busy")}
  }
  function permissions(){
    const matrix=[
      ["Xem hóa đơn, hàng hóa và số liệu",4],
      ["Đối soát, ghi chú và xử lý thư",3],
      ["Tải XML gốc và xuất Excel",3],
      ["Tạo công ty, sửa hồ sơ và email dự kiến",2],
      ["Mời và gỡ Kế toán hoặc Chỉ xem",2],
      ["Phân công xử lý thư và xem nhật ký công ty",2],
      ["Chỉ định Admin, khóa tài khoản và thu hồi phiên",1],
      ["Kết nối email, đặt lịch và quét thủ công",1],
      ["Truy cập kho chung, cách ly và nhật ký hệ thống",1]
    ];
    return table(["Chức năng",...Object.values(roles)],matrix.map(([label,count])=>[label,
      ...Object.keys(roles).map((_,i)=>i<count?badge("Có","ok"):"Không")]));
  }
  async function assignments(row){
    const guard=requestId;
    dialog("Vai trò theo công ty",`<div class="identity"><strong>${esc(row.fullName)}</strong><p>${esc(row.email)}</p></div><section id="links" aria-live="polite">Đang tải phân công…</section>
      <p>Chỉ hiển thị các công ty bạn quản lý.</p>`);
    const el=$("links");
    try{
      const base=view==="accounts"?"/admin/users/"+row.id:scope()+"/members/"+row.userId;
      const result=await api(base+"/roles",null,"GET",controller.signal);
      if(guard!==requestId||!el.isConnected)return;
      el.innerHTML=!result.length?"Chưa có phân công.":result.map(x=>`<div class="row spread"><div><b>${esc(x.name)}</b>
        <small>MST ${esc(x.taxId)} · ${date(x.assignedAt)}</small></div>${badge(roles[x.role])}</div>`).join("");
    }catch(err){if(el.isConnected){el.textContent=err.message;recheck()}}
  }
  function auditTools(){
    const input=(name,label,type="text")=>`<label>${label}<input name="${name}" type="${type}" maxlength="256" value="${esc(criteria[name])}"></label>`;
    const companies=view==="log"?optionsField("scopeId","Công ty",{"":"Tất cả công ty",...Object.fromEntries(me.companies.map(c=>[c.id,c.name+" · "+c.taxId]))},criteria.scopeId):
      `<label>Công ty<select disabled><option>${esc(company.name)}</option></select></label>`;
    dialog("Lọc nhật ký",`<p>Thời gian Việt Nam (UTC+7) · Tính cả ngày kết thúc.</p><div class="two">${companies}
      ${optionsField("source","Nguồn thao tác",{"":"Tất cả",...sourceNames},criteria.source)}
      ${input("actor","Tên người thực hiện")}${input("target","Đối tượng · tên hoặc ID")}
      ${input("from","Từ ngày","date")}${input("to","Đến ngày","date")}
      ${input("action","Mã thao tác","search")}
      ${optionsField("result","Kết quả",{"":"Tất cả",success:"Thành công",denied:"Từ chối (4xx)",error:"Lỗi (5xx)"},criteria.result)}</div>
      <small>Mã thao tác nằm dưới tên hoạt động, ví dụ exports, members, Sync.</small>`,
      "Áp dụng",async data=>{
        if(data.from&&data.to&&data.from>data.to)throw Error("Ngày kết thúc phải từ ngày bắt đầu trở đi.");
        criteria=Object.fromEntries(Object.entries(data).map(([k,v])=>[k,v.trim()]).filter(([,v])=>v));
        closeBox();await applyAudit();
      },true);
  }
  function applyAudit(){
    page=1;
    const labels={source:sourceNames,result:{success:"Thành công",denied:"Từ chối",error:"Lỗi"},scopeId:Object.fromEntries(me.companies.map(c=>[c.id,c.name]))};
    const names={scopeId:"Công ty",actor:"Người",target:"Đối tượng",source:"Nguồn",from:"Từ",to:"Đến",action:"Mã",result:"Kết quả"};
    const text=Object.entries(criteria).map(([k,v])=>names[k]+" · "+(labels[k]?.[v]||v)).join("  /  ");
    $("auditCriteria").innerHTML=text?`<span>${esc(text)}</span>${act("clear","Xóa lọc","x","link")}`:"";
    return list();
  }
  async function action(raw){
    const [,cmd,id]=raw.split(":");
    if(cmd==="next"||cmd==="prev"){page+=cmd==="next"?1:-1;return reload()}
    if(cmd==="retry")return reload();
    if(cmd==="audit")return auditTools();
    if(cmd==="clear"){criteria={};return applyAudit()}
    if(cmd==="links")return assignments(rows.find(x=>(x.userId||x.id)===id));
    if(!overview)return;
    if(cmd==="status")return show("invoices",{status:id});
    if(cmd==="vendor")return show("invoices",{sellerTaxId:overview.suppliers[id].taxId,currency:overview.unit});
    if(cmd==="pending"||cmd==="bills")return choose(id,cmd==="pending"?"tasks":"invoices");
    if(cmd==="issue")return show("mailboxes",{term:company.taxId});
  }
  return {reset,home,action,parameters,permissions,sourceNames,pager,bindPager,fail};
})();
