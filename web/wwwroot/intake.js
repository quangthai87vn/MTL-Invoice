"use strict";
function connectionBadge(status){
  if(status==="Connected")return badge("Đã kết nối","ok");
  return badge(({Paused:"Tạm dừng",ChangePending:"Chờ xác nhận"})[status]||"Chờ kết nối","pending");
}
const intakeButton=(act,text,primary=false)=>button("intake:"+act,text,"",primary?"primary":"link");
const periods={off:"Chỉ tệp đính kèm",misa:"Cho phép MISA",all:"Cho phép 6 cổng đã duyệt"};
const scanLabel={Queued:"Đang chờ",Running:"Đang quét",Done:"Hoàn tất",Failed:"Lỗi",Cancelled:"Đã hủy"};
const adminPath="/admin/mailboxes";
function intakePage(initial={}){
  const mail=view==="mailboxes",history=view==="history";
  const hint={
    mailboxes:"Chọn công ty để kết nối IMAP, đặt lịch hoặc quét hộp thư.",
    runs:"Theo dõi từng lần đồng bộ, kể cả các hộp thư đã thay đổi.",
    history:"Kiểm tra bản sao XML và xác nhận công ty trước khi nhập.",
    quarantine:"XML chưa đủ căn cứ xác định chủ sở hữu. Không tính vào sổ hóa đơn."
  }[view];
  $("content").innerHTML=`<div class="head"><div><h1>${sections[view][0]}</h1><p>${hint}</p></div>
    ${button("intake:refresh","Làm mới","clock")}</div>
    <section class="panel">${mail?`<div class="tools">${icon("search")}<input id="q" type="search" placeholder="Tìm công ty, MST, email…" aria-label="Tìm hộp thư"></div>`:""}
    ${!history&&!mail?`<div class="tools"><select id="ownerFilter" aria-label="Lọc công ty"><option value="">Tất cả công ty</option>
      ${me.companies.map(x=>`<option value="${x.id}">${esc(x.shortName)}</option>`).join("")}</select></div>`:""}
    <div id="list" aria-live="polite"></div></section>`;
  if($("q"))$("q").value=initial.term||"";
  if(view==="runs"&&initial.mailboxId){
    $("ownerFilter").value=initial.companyId;
    $("ownerFilter").dataset.mailbox=initial.mailboxId;
    $("ownerFilter").after(Object.assign(document.createElement("span"),{id:"mailLabel",textContent:initial.address}));
  }
  if($("q"))$("q").oninput=()=>{page=1;clearTimeout(searchDelay);searchDelay=setTimeout(intakeList,250)};
  if($("ownerFilter"))$("ownerFilter").onchange=()=>{page=1;delete $("ownerFilter").dataset.mailbox;$("mailLabel")?.remove();intakeList()};
  return intakeList();
}
async function intakeList(){
  const ticket=++requestId,el=$("list");
  controller?.abort();controller=new AbortController();
  clearTimeout(searchDelay);
  const params=new URLSearchParams(workspace.parameters());
  if($("ownerFilter")?.dataset.mailbox)params.set("mailboxId",$("ownerFilter").dataset.mailbox);
  if($("q"))params.set("q",$("q").value.trim());
  if($("ownerFilter")?.value)params.set("companyId",$("ownerFilter").value);
  el.innerHTML='<p class="empty">Đang kiểm tra…</p>';
  try{
    const data=await api("/admin/"+view+"?"+params,null,"GET",controller.signal);
    if(ticket!==requestId)return;
    if(view==="history"&&!data.mounted){
      el.innerHTML=`<div class="empty">${icon("bill")}<h2>Chưa gắn bản sao lịch sử</h2><p>Gắn thư mục bản sao tại /history ở chế độ chỉ đọc rồi làm mới.</p></div>`;
      return;
    }
    rows=data.items||data.sources;page=data.page||1;
    const head={
      mailboxes:["Công ty / MST","Email nhận hóa đơn","Lịch quét","Kết nối",""],
      runs:["Thời gian","Hộp thư","Thư mới / tệp","Trạng thái"],
      quarantine:["Phát hiện","Nguồn","MST dự kiến / XML","Lý do"],
      history:["Nguồn cũ","Tệp XML","Công ty đã duyệt","Đối chiếu Excel",""]
    }[view];
    const intro=view==="history"?`<div class="inventory"><b>${data.physical} tệp XML</b> · ${data.unique} mã băm riêng · ${data.unsupported} mục ngoài phạm vi</div>`:"";
    const body=rows.map((row,i)=>{
      if(view==="mailboxes"){
        const m=row.current;
        return [`<strong>${esc(row.name)}</strong><small>${esc(row.taxId)}</small>${m?`<small>Kết nối · ${esc(row.connectedBy||"Chưa xác định")}</small>`:""}`,
          `${esc(m?.address||row.proposedEmail)}<small>${!m?"Email dự kiến":m.address!==row.proposedEmail?"Đề nghị đổi sang "+esc(row.proposedEmail):esc(m.host)+" · TLS 993"}</small>`,
          !m?"—":`${m.paused?"Tạm dừng":m.automatic?m.minutes+" phút":"Thủ công"}<small>${esc(periods[m.portals])}</small><small>Quét gần nhất · ${row.lastScan?date(row.lastScan):"—"}</small>`,
          m?.running?badge("Đang quét"):m?.issue?badge("Lỗi IMAP","pending"):connectionBadge(row.status),
          intakeButton("box:"+i,m?"Quản lý":"Kết nối")];
      }
      if(view==="runs")return [`${date(row.queuedAt)}<small>${row.manual?"Thủ công":"Tự động"}</small>`,
        `<strong>${esc(row.shortName)}</strong><small>${esc(row.address)}</small>`,String(row.processed)+" / "+row.received,
        badge(scanLabel[row.state],row.state==="Done"?"ok":row.error?"pending":"")+`<small>${esc(row.error)}</small>`];
      if(view==="quarantine")return [date(row.createdAt),
        `<strong>${esc(row.company||"Chưa xác định")}</strong><small>${esc(row.source==="(unassigned)"?"XML ngoài chỉ mục":row.source)}</small>`,
        `${esc(row.expected||"—")}<small>${esc(row.buyer||"Thiếu hoặc chưa xác định")}</small>`,
        `${esc(row.reason)}<small title="${esc(row.digest)}">SHA-256 · ${esc(row.digest.slice(0,12))}…</small>`];
      return [`<strong>${esc(row.name==="(unassigned)"?"XML ngoài chỉ mục":row.name)}</strong>`,
        `${row.count}<small>${row.missing?"Thiếu "+row.missing+" tệp":""}</small>`,
        esc(me.companies.find(x=>x.id===row.mapping?.companyId)?.shortName||"Chưa gán"),
        esc(row.problem||row.workbook),row.problem?"—":intakeButton("preview:"+i,"Xem trước")];
    });
    const paging=data.total?workspace.pager(data):"";
    el.innerHTML=intro+(rows.length?table(head,body)+paging:'<div class="empty"><h2>Chưa có dữ liệu</h2></div>');
    workspace.bindPager();
    if(rows.some(x=>x.current?.running||["Queued","Running"].includes(x.state)))
      searchDelay=setTimeout(()=>{if(ticket===requestId&&!box.open)intakeList()},3000);
  }catch(err){if(ticket===requestId)workspace.fail(el,err)}
}
function mailboxIdentity(row){
  return `<div class="identity"><strong>${esc(row.name)}</strong><small>MST ${esc(row.taxId)} · ${esc(row.current?.address||row.proposedEmail)}</small></div>`;
}
function optionsField(key,title,items,value){
  return `<label>${title}<select name="${key}">${Object.entries(items).map(([id,text])=>`<option value="${esc(id)}" ${id===value?"selected":""}>${esc(text)}</option>`).join("")}</select></label>`;
}
function settings(m){
  return `<div class="two">${field("from","Quét từ ngày",m?.from||"2026-01-01",'type=date min="1990-01-01"')}
    ${field("minutes","Chu kỳ (phút)",m?.minutes||5,'type=number min="1" max="1440"')}</div>`+
    optionsField("mode","Chế độ",{manual:"Quét thủ công",auto:"Tự động theo lịch",pause:"Tạm dừng"},m?.paused?"pause":m?.automatic?"auto":"manual")+
    optionsField("portals","Tra cứu liên kết",periods,m?.portals||"off")+
    "<small>Khi bật tra cứu, nhà cung cấp có thể nhận mã tra cứu và thông tin trong liên kết.</small>";
}
const scheduleData=d=>({from:d.from,minutes:Number(d.minutes),automatic:d.mode==="auto",paused:d.mode==="pause",portals:d.portals});
async function intakeDone(note){
  closeBox();await loadMe();notify(note);
}
function configure(row,wizard=false){
  const m=row.current;
  const changed=m&&m.address!==row.proposedEmail;
  dialog("Kiểm tra kết nối",(wizard?governance.steps(2):"")+mailboxIdentity(row)+
    (changed?`<p class="info">Địa chỉ mới · ${esc(row.proposedEmail)}. Lịch sử cũ sẽ giữ nguyên.</p>`:"")+
    field("host","Máy chủ IMAP · TLS 993",m?.host||"",'placeholder="imap.example.org" maxlength=254')+
    field("username","Tên đăng nhập",changed?row.proposedEmail:m?.username||row.proposedEmail,"autocomplete=off")+
    field("password","Mật khẩu ứng dụng","","type=password autocomplete=off maxlength=1024"),
    "Kiểm tra kết nối",async (input,form)=>{
      const result=await api(adminPath+"/test",{...input,companyId:row.companyId,address:row.proposedEmail});
      if(!form.isConnected)return;
      dialog("Xác nhận hộp thư",`<p class="info">Kết nối thành công · ${esc(row.proposedEmail)}</p><strong>${esc(row.name)} · MST ${esc(row.taxId)}</strong>`+
        field("taxId","Nhập lại MST để xác nhận","","autocomplete=off")+
        settings(m&&!changed&&m.host===input.host&&m.username===input.username?m:null)+(m?governance.proof("mailbox"):""),
        "Xác nhận và lưu",async (d,f)=>{
          await api(adminPath,{companyId:row.companyId,taxId:d.taxId,previousId:m?.id||null,ticket:result.ticket,schedule:scheduleData(d)});
          if(f.isConnected){if(wizard)await choose(row.companyId,"members");else await intakeDone("Đã lưu kết nối.")}
        });
    });
}
function manageBox(row,i){
  const m=row.current;
  if(!m)return configure(row);
  dialog("Cấu hình email",mailboxIdentity(row)+'<div id="syncFacts">Đang đọc sổ công ty…</div>'+
    (m.issue?`<p class="error">${esc(m.issue)}</p>`:"")+
    (m.address!==row.proposedEmail?`<p class="info">Email dự kiến mới · ${esc(row.proposedEmail)}. Chọn Đổi kết nối để xác nhận.</p>`:"")+
    `<div class="row wrap">${intakeButton("runs:"+i,"Lịch sử quét")}${intakeButton("connect:"+i,"Đổi kết nối")}${intakeButton("test:"+i,"Thử IMAP")}
    ${m.paused||m.running?"":intakeButton("scan:"+i,"Quét ngay")}</div><p id="probeStatus" role="status"></p>`+
    settings(m)+`<small>Kết nối · ${esc(row.connectedBy||"Chưa xác định")} · Lần quét gần nhất · ${row.lastScan?date(row.lastScan):"—"}</small><small>Lần tới · ${m.nextAt?date(m.nextAt):"—"} &nbsp; UID gần nhất · ${m.lastUid??"—"}</small>`,
    "Lưu lịch quét",async (d,f)=>{
      await api(adminPath+"/"+m.id+"/schedule",{...scheduleData(d),adminVersion:m.adminVersion});
      if(f.isConnected)await intakeDone("Đã cập nhật lịch quét.");
    });
  const summary=$("syncFacts");
  api("/companies/"+row.companyId+"/sync-summary").then(x=>{
    summary.innerHTML=`<strong>Sổ công ty · ${x.items} dòng hàng</strong>`+
      (x.totals.map(t=>`<span>${t.count} hóa đơn · ${money(t.gross)} ${esc(t.currency)}</span>`).join("")||"<span>Chưa có hóa đơn đủ dữ liệu</span>")+
      `<span>${x.pending} mục chờ xử lý · ${x.suspect} bản nghi trùng</span>`;
  }).catch(err=>summary.textContent=err.message);
}
const money=n=>n==null?"—":n.toLocaleString("vi-VN",{maximumFractionDigits:8});
function reconcile(data){
  const lines=(title,groups)=>groups.length?`<h3>${title}</h3>`+table(["Kỳ lập","HĐ","Hàng","Trước thuế","GTGT","Thanh toán"],
    groups.map(x=>[esc(x.month+" · "+x.currency),x.bills,x.items,money(x.net),money(x.vat),money(x.gross)])):"";
  const names={Accepted:"Đủ dữ liệu",Review:"Cần xử lý",Suspect:"Nghi trùng",Missing:"Thiếu tệp",Quarantine:"Cách ly",Unassigned:"Chưa gán"};
  return `<div class="identity"><strong>${esc(data.source==="(unassigned)"?"XML ngoài chỉ mục":data.source)}</strong><small>${esc(data.workbook)}</small></div>
    <div class="row wrap">${Object.keys(names).map(k=>{const n=data.rows.filter(x=>x.state===k).length;return n?badge(names[k]+" · "+n,k==="Accepted"?"ok":"pending"):""}).join("")}</div>`+
    lines("Dự kiến từ nguồn",data.proposed)+lines("Đã nhập từ nguồn",data.imported)+lines("Tổng công ty",data.company)+
    (data.storageIssues.length?`<p class="error">Kho đích có ${data.storageIssues.length} lỗi. Nhập lại chỉ khôi phục tệp thiếu từ bản sao khớp mã băm.</p>`+
      data.storageIssues.map(x=>`<small>${esc(x.hash)} · ${x.reason==="Missing"?"Thiếu tệp":"Không đọc được hoặc sai mã băm"}</small>`).join(""):"")+
    `<p>${data.missing.length||data.extra.length?"Chưa khớp · "+data.missing.length+" thiếu, "+data.extra.length+" dư.":"Không chênh lệch mã băm của hóa đơn đủ dữ liệu."}</p>`+
    `<details><summary>Chi tiết mã băm và ngoại lệ</summary>${data.rows.map(x=>`<small>${esc(x.hash)} · ${esc(x.reason||names[x.state])}${x.difference?" · Lệch tổng":""}</small>`).join("")}</details>`;
}
async function preview(row){
  const selected=row.mapping?.companyId||company?.id;
  const guard=requestId;
  const data=await api("/admin/history/preview?source="+encodeURIComponent(row.name)+(selected?"&companyId="+selected:""));
  if(guard!==requestId)return;
  const co=me.companies.find(x=>x.id===data.companyId);
  const map=!data.mapping&&co;
  const label=map?"Xác nhận nguồn":data.mapping?"Nhập lịch sử":"Đưa vào cách ly";
  dialog("Đối chiếu lịch sử",reconcile(data)+
    (co?`<p class="info">${esc(co.name)} · MST ${esc(co.taxId)}${map?". Chọn đúng công ty trên thanh trên trước khi xác nhận. Ánh xạ được giữ cố định.":""}</p>`:"<p>Chưa gán công ty. Chỉ chuyển vào khu vực hạn chế.</p>")+
    (map?field("taxId","Nhập MST để duyệt nguồn","","autocomplete=off"):"")+`<p role="status" id="batch"></p>`,
    data.rows.length&&!data.storageIssues.some(x=>x.reason==="Corrupt")?label:null,async (input,form)=>{
      const body={source:row.name,companyId:data.companyId,revision:data.revision};
      if(map)await api("/admin/history/map",{...body,taxId:input.taxId});
      else{
        while(form.isConnected){
          const result=await api("/admin/history/import",{...body,confirm:true});
          if(!form.isConnected)return;
          $("batch").textContent="Còn "+result.remaining+" mục. Đóng để dừng sau lô hiện tại.";
          if(!result.remaining)break;
        }
      }
      if(form.isConnected)await intakeDone(map?"Đã duyệt. Xem trước lần nữa để nhập.":"Đã xử lý. Xem trước để đối chiếu.");
    },true);
}
async function intakeAction(value){
  if(!me?.systemAdmin)return;
  const [,act,i]=value.split(":"),row=rows[Number(i)];
  if(act==="runs")return show("runs",{companyId:row.companyId,mailboxId:row.current.id,address:row.current.address});
  if(act==="box")return manageBox(row,i);
  if(act==="connect")return configure(row);
  if(act==="test"){
    const el=$("probeStatus");el.textContent="Đang thử IMAP…";
    try{await api(adminPath+"/"+row.current.id+"/test",{});el.textContent="Kết nối thành công."}
    catch(err){el.textContent=err.message}
    return;
  }
  if(act==="scan"){
    const f=$("edit");
    try{await api(adminPath+"/"+row.current.id+"/scan",{});if(f.isConnected){closeBox();await intakeList();notify("Đã đưa vào hàng đợi.")}}
    catch(err){if(f.isConnected)$("probeStatus").textContent=err.message}
    return;
  }
  if(act==="preview")return preview(row);
  if(act==="next")page++;
  if(act==="prev")page--;
  return intakeList();
}
