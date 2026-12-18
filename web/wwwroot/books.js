"use strict";
const books=(()=>{
  const views=["invoices","tasks"];
  const reviews={Pending:"Chờ đối soát",Checked:"Đã đối soát",Supplement:"Cần bổ sung"};
  const states={Open:"Đang chờ",Closed:"Đã xử lý"};
  const titles={...reviews,...states};
  const status=s=>badge(titles[s],s==="Checked"||s==="Closed"?"ok":s==="Supplement"?"need":"pending");
  const day=s=>s?s.split("-").reverse().join("/"):"—";
  const value=(n,c)=>n==null?"—":money(n)+" "+(c==="VND"?"₫":esc(c));
  const btn=(act,text,ic="",cls="")=>button("book:"+act,text,ic,cls);
  const opt=(v,name,selected)=>`<option value="${esc(v)}" ${v===selected?"selected":""}>${esc(name)}</option>`;
  const viewingBills=()=>view==="invoices";
  const url=()=>scope()+"/"+(viewingBills()?"invoices":"review-tasks");
  const params=o=>new URLSearchParams(Object.entries(o).filter(([,x])=>x!==undefined&&x!==""));
  let data,term,filter,period,tab,size,sort,work;
  function reset(){
    data=null;term=period="";filter={};tab="All";size=20;sort="newest";
    work?.abort();
  }
  function criteria(){
    const f={...filter};
    if(term)f.q=term;
    if(tab!=="All")f.status=tab;
    if(period){
      const [year,month,length]=period.split("-").map(Number);
      f.from=new Date(Date.UTC(year,month-1,1)).toISOString().slice(0,10);
      f.to=new Date(Date.UTC(year,month-1+length,0)).toISOString().slice(0,10);
      f.dateBasis="issued";
    }
    return f;
  }
  function open({status,...initial}={}){
    filter=initial;tab=status||"All";
    work=new AbortController();
    if(!viewingBills())tab="Open";
    $("content").innerHTML=`<section id="book"><div class="head"><div><h1>${sections[view][0]}</h1>
      <p id="context">${esc(company.name)}</p></div><div id="bookActions" class="row wrap"></div></div>
      <div id="metrics"></div><section class="panel">
      <div class="tabs" id="bookTabs" aria-label="Trạng thái"></div>
      <div class="toolbar"><label class="lookup">${icon("search")}<input id="query" type="search" maxlength="160" placeholder="${viewingBills()?"Tìm số hóa đơn, nhà cung cấp, MST, hàng hóa…" :role()==="Viewer"?"Tìm theo lý do cần xử lý…":"Tìm người gửi, lý do, người phụ trách, ghi chú…"}" aria-label="Tìm kiếm"></label>
      <div id="tools"></div></div><div id="list" aria-live="polite"></div></section><div id="omitted"></div></section>`;
    $("query").oninput=e=>{
      clearTimeout(searchDelay);
      term=e.target.value.trim();
      controller?.abort();requestId++;page=1;
      $("bookActions").replaceChildren();
      searchDelay=setTimeout(refresh,260);
    };
    return refresh();
  }
  function stats(d,interactive=false){
    const metric=(iconName,name,amount)=>{
      const tag=interactive?"button":"div";
      return `<${tag} ${interactive?'data-act="nav:invoices"':""} class="panel metric"><span>${icon(iconName)}</span><div><p>${name}</p><strong>${amount}</strong></div></${tag}>`;
    };
    const amounts=field=>d.amounts.map(a=>`<span>${value(a[field],a.currency)}</span>`).join("")||"—";
    return metric("bill","Hóa đơn",d.total+` <small>· ${d.lines} dòng hàng</small>`)+
      metric("cash","Tiền trước thuế",amounts("net"))+metric("percent","Thuế GTGT",amounts("vat"))+metric("wallet","Tổng thanh toán",amounts("gross"));
  }
  function periods(){
    const year=Number(new Date().toLocaleDateString("en-US",{timeZone:"Asia/Ho_Chi_Minh",year:"numeric"}));
    let html=opt("","Tất cả thời gian",period);
    for(let y=year+1;y>=year-5;y--){
      html+=`<optgroup label="Năm ${y}">`;
      for(let q=4;q>0;q--)html+=opt(`${y}-${q*3-2}-3`,`Quý ${q}/${y}`,period);
      for(let m=12;m>0;m--)html+=opt(`${y}-${m}-1`,`Tháng ${m}/${y}`,period);
      html+="</optgroup>";
    }
    return html;
  }
  function tools(){
    const n=Object.keys(filter).length;
    $("tools").innerHTML=(term||period||n||tab!==(viewingBills()?"All":"Open")?btn("clear","Xóa lọc","","link"):"")+
      (viewingBills()?`<select id="period" aria-label="Kỳ hóa đơn">${periods()}</select>`+
      btn("filters","Bộ lọc"+(n?" ("+n+")":""),"filter",n?"chosen":""):"");
    if($("period"))$("period").onchange=e=>{
      period=e.target.value;
      if(period){delete filter.from;delete filter.to;delete filter.dateBasis}
      return firstPage();
    };
  }
  function pagination(d){
    const last=Math.ceil(d.total/size),go=(n,label)=>`<button type="button" data-act="book:page:${n}" aria-label="${n<page?"Trang trước":"Trang sau"}" ${n<1||n>last?"disabled":""}>${label}</button>`;
    const numbers=[...new Set([1,page-1,page,page+1,last])].filter(k=>k>=1&&k<=last);
    return `<div class="row spread pages wrap"><span>${(page-1)*size+1}–${Math.min(d.total,page*size)} / <b>${d.total}</b> ${viewingBills()?"hóa đơn":"việc"}</span>
      <div class="row wrap"><select id="size" aria-label="Số dòng mỗi trang">${[10,20,25,50,100].map(n=>opt(n,n+" dòng",size)).join("")}</select>
      ${go(page-1,"‹")}${numbers.map((n,i)=>(i&&n-numbers[i-1]>1?" … ":"")+`<button data-act="book:page:${n}" aria-label="Trang ${n}" ${n===page?'aria-current="page"':""}>${n}</button>`).join("")}${go(page+1,"›")}</div></div>`;
  }
  function listing(d){
    if(!d.total)return `<div class="empty">${icon("search")}<h2>${viewingBills()?"Chưa có hóa đơn phù hợp":"Không có việc phù hợp"}</h2><p>${term||tab!=="All"||period||Object.keys(filter).length?"Thử thay đổi bộ lọc.":"Chưa có dữ liệu trong phạm vi này."}</p>${btn("clear","Xóa bộ lọc")}</div>`;
    const grid=viewingBills()?table(["Ngày lập","Số hóa đơn","Nhà cung cấp","Thuế GTGT","Tổng thanh toán","Trạng thái",""],d.items.map(x=>[
      day(x.issueDate),`<div>${btn("detail:"+x.id,esc(x.number),"","link")}<small>${esc(x.series)}</small></div>`,
      `<div class="vendor" title="${esc(x.seller)}"><span>${esc(x.seller)}</span><small>${esc(x.sellerTaxId)}</small></div>`,
      value(x.vat,x.currency),`<strong>${value(x.gross,x.currency)}${x.arithmeticWarning?' <span class="danger" title="Lệch tổng XML">!</span>':""}</strong>`,
      status(x.reviewStatus),icon("next")])):table(["Tiếp nhận","Lý do","Hạn xử lý","Trạng thái",""],d.items.map(x=>[
        `<div>${x.receivedAt?date(x.receivedAt):x.createdAt?date(x.createdAt):"Chưa rõ ngày"}<small>${esc(x.address)}</small></div>`,
        `<div>${esc(x.reason)}<small>${esc(x.sender)}</small></div>`,day(x.due),
        `<div>${status(x.state)}<small>${esc(x.handler||(d.editable?"Chưa phân công":""))}</small></div>`,btn("detail:"+x.id,"Chi tiết","","link")]));
    return grid+pagination(d);
  }
  function render(d){
    data=d;page=d.page;
    const bills=viewingBills(),source=d.boxes?.find(x=>x.kind==="IMAP");
    $("context").textContent=bills?(source?.address||company.name)+"  ·  MST "+company.taxId:"Việc cần theo dõi của "+company.shortName+". Các mục này không cộng vào sổ hóa đơn.";
    $("metrics").innerHTML=bills?stats(d):"";
    $("bookTabs").innerHTML=Object.entries({All:"Tất cả",...(bills?reviews:states)}).map(([key,title])=>
      `<button type="button" data-act="book:tab:${key}" aria-pressed="${tab===key}">${title} <span>${d.counts[key]||0}</span></button>`).join("");
    $("bookActions").innerHTML=tool("book:reload","refresh","Tải lại")+
      (bills&&me.systemAdmin&&source?btn("scan","Quét ngay","refresh"):"")+
      (bills&&d.editable?btn("export","Xuất Excel","excel","primary"):"");
    tools();
    const allLabels={from:"Từ",to:"Đến",number:"Số",series:"Ký hiệu",product:"Hàng",min:"Tối thiểu",max:"Tối đa",seller:"Bán",buyer:"Mua",
      source:"Nguồn",sellerTaxId:"MST bán",tax:"Thuế",currency:"Tiền",mailboxId:"Hộp thư",dateBasis:"Ngày",missingBuyerTax:"Thiếu MST mua"};
    const notes=Object.entries(filter).map(([k,v])=>allLabels[k]+" "+(k==="mailboxId"?d.boxes.find(x=>x.id===v)?.address:k==="dateBasis"?"nhận":k==="from"||k==="to"?day(v):k==="missingBuyerTax"?"":v));
    const el=$("list");
    el.innerHTML=(notes.length?`<p class="applied">${esc(notes.join(" · "))}</p>`:"")+listing(d);
    el.querySelectorAll("tbody tr").forEach(tr=>tr.onclick=e=>{if(!e.target.closest("button"))tr.querySelector("button")?.click()});
    if(bills&&d.total){
      for(const [i,a,b] of [[0,"newest","oldest"],[4,"highest","lowest"]]){
        const th=el.querySelectorAll("th")[i];
        th.innerHTML=btn("sort:"+(sort===a?b:a),th.textContent+(sort===a?" ↓":sort===b?" ↑":""),"","link");
      }
    }
    if($("size"))$("size").onchange=e=>{size=Number(e.target.value);firstPage()};
    $("omitted").innerHTML=bills?btn("queue",d.pending+" việc chờ xử lý","mail","link")+
      (d.suspect?`<span>${d.suspect} bản nghi trùng</span>`:"")+
      (d.quarantine?`<span>${d.quarantine} mục cách ly</span>`:"")+
      (d.amounts.some(a=>a.warnings)?'<span class="danger">Có tổng tiền khác phép cộng trên XML</span>':""):"";
  }
  function firstPage(){page=1;return refresh()}
  async function refresh(){
    clearTimeout(searchDelay);
    const guard=++requestId,el=$("list");
    controller?.abort();controller=new AbortController();
    const p={...criteria(),page,pageSize:size,...(viewingBills()?{sort}:{})};
    $("bookActions").innerHTML="";el.setAttribute("aria-busy","true");
    if(!data)el.innerHTML='<p class="empty">Đang tải dữ liệu…</p>';
    try{
      const result=await api(url()+"?"+params(p),null,"GET",controller.signal);
      if(guard===requestId)render(result);
    }catch(err){
      if(guard!==requestId)return;
      data=null;closeBox();
      for(const k of ["metrics","bookTabs","omitted","tools"])$(k).replaceChildren();
      el.innerHTML=`<div class="empty"><p>${esc(err.message)}</p>${btn("clear","Tải lại")}</div>`;
      await recheck();
    }finally{if(guard===requestId)el.removeAttribute("aria-busy")}
  }
  function filters(){
    const f=filter,field=(k,title,attrs="")=>`<label>${title}<input name="${k}" value="${esc(f[k])}" maxlength="160" ${attrs}></label>`;
    const pick=(k,title,options)=>optionsField(k,title,{"":"Tất cả",...Object.fromEntries(options.map(x=>[x,x]))},f[k]||"");
    dialog("Lọc hóa đơn",optionsField("dateBasis","Lọc theo",{issued:"Ngày lập hóa đơn",received:"Ngày nhận thư"},f.dateBasis||"issued")+
      '<div class="two">'+field("from","Từ ngày","type=date")+field("to","Đến ngày","type=date")+
      field("seller","Nhà cung cấp")+field("sellerTaxId","MST người bán")+
      field("number","Số hóa đơn")+field("series","Ký hiệu")+
      field("product","Mã hoặc tên hàng")+pick("tax","Thuế suất",data.taxes)+
      field("min","Thanh toán từ","type=number step=any")+field("max","Thanh toán đến","type=number step=any")+
      pick("currency","Loại tiền",data.currencies)+pick("source","Nguồn",data.sources)+
      optionsField("mailboxId","Hộp thư",{"":"Tất cả",...Object.fromEntries(data.boxes.map(x=>[x.id,x.address+" · "+x.kind]))},f.mailboxId||"")+
      field("buyer","Tên hoặc MST người mua")+'</div>'+
      `<label class="check"><input type="checkbox" name="missingBuyerTax" ${f.missingBuyerTax?"checked":""}>Thiếu MST người mua</label><small>XML thiếu MST được cách ly khi nhập. Quản trị viên hệ thống có thể kiểm tra khu vực này.</small>`,
      "Áp dụng",async values=>{
        const next=Object.fromEntries(Object.entries(values).map(([k,v])=>[k,v.trim()]).filter(([,v])=>v!==""));
        if(next.from&&next.to&&next.from>next.to)throw Error("Kiểm tra lại khoảng ngày.");
        for(const k of ["min","max"])if(k in next)next[k]=Number(next[k]);
        if(next.min>next.max)throw Error("Kiểm tra lại khoảng tiền.");
        if(next.missingBuyerTax)next.missingBuyerTax=true;
        if(next.from||next.to)period="";
        if(next.dateBasis==="issued"||(!next.from&&!next.to))delete next.dateBasis;
        filter=next;closeBox();await firstPage();
      },true);
  }

  const changeLog=d=>d.history.length?"<h3>Lịch sử thay đổi</h3>"+d.history.map(h=>
    `<div class="change"><strong>${esc(h.actor)}</strong><small>${date(h.at)} · ${esc(titles[h.before])} → ${esc(titles[h.after])}${h.due?" · Hạn "+day(h.due):""}</small><p>${esc(h.note)}</p></div>`).join(""):"";
  function handlerInput(d){
    const people=Object.fromEntries((d.choices||[]).map(x=>[x.id,x.fullName]));
    if(d.handler)people[d.handler.id]=d.handler.fullName;
    people[me.id]=me.fullName+" (tôi)";
    return optionsField("handlerId","Người phụ trách",people,d.handler?.id||me.id);
  }
  const editor=(d,bill)=>!d.editable?"":optionsField("status","Trạng thái",bill?reviews:states,d.reviewStatus||d.state)+
    (bill?"":handlerInput(d)+`<label>Hạn xử lý<input type="date" name="due" value="${esc(d.due)}"></label>`)+
    `<label>${bill?"Ghi chú đối soát":"Kết quả xử lý"}<textarea name="note" maxlength="2000" rows="3" placeholder="${bill?"Thêm ghi chú nội bộ…":"Ghi kết quả trước khi đóng việc…"}"></textarea></label>`;
  function billBody(d){
    const pair=(title,name,tax)=>`<div><small>${title}</small><h3>${esc(name)}</h3><p>MST ${esc(tax)}</p></div>`;
    return `<div class="row spread wrap">${status(d.reviewStatus)}<p>${esc(d.series)} · Lập ngày ${day(d.issueDate)}</p></div>
      <div class="two">${pair("Nhà cung cấp",d.seller,d.sellerTaxId)}${pair("Đơn vị mua",d.buyer,d.buyerTaxId)}</div>
      <div class="identity">${d.receipts.map(r=>`<div class="row wrap spread"><span>${esc(r.address)} · ${esc(r.source)}</span><small>${r.receivedAt?"Nhận "+date(r.receivedAt):"Chưa rõ ngày nhận"}</small></div>`).join("")}</div>
      <div class="row spread wrap"><h3>Hàng hóa và dịch vụ · ${d.items.length}</h3>${d.editable?btn("xml:"+d.id,"Tải XML","download"):""}</div>
      <div class="lines">${table(["Mặt hàng","SL","Đơn giá","Thành tiền"],d.items.map(x=>[
        `<div>${esc(x.name)}<small>${esc([x.code,x.unit,x.vatRate].filter(Boolean).join(" · "))}${x.discount?" · CK "+money(x.discount):""}</small></div>`,
        money(x.quantity),money(x.price),money(x.amount)]))}</div>
      <div class="sums">${[["Tiền trước thuế",d.net],["Thuế GTGT",d.vat],["Tổng thanh toán",d.gross]].map(([title,v])=>
        `<div class="row spread"><span>${title}</span><strong>${value(v,d.currency)}</strong></div>`).join("")}</div>
      ${d.confirmedVnd?'<p class="info">Quản trị viên đã xác nhận VND. XML gốc thiếu thẻ DVTTe và được giữ nguyên.</p>':""}
      ${d.arithmeticWarning?'<p class="danger">Tổng thanh toán trên XML khác tiền trước thuế cộng thuế.</p>':""}`;
  }
  function currencyReview(d){
    const v=d.vnd;
    if(!v)return "";
    return `<section class="identity">
      <h3>Kiểm tra đơn vị tiền tệ</h3>
      <p>${esc(v.seller)} · MST ${esc(v.sellerTax)}</p>
      <p>Hóa đơn ${esc(v.number)} · ${esc(v.series)} · ${day(v.date)}</p>
      <p>Trước thuế ${money(v.net)} · Thuế ${money(v.vat)} · Tổng ${money(v.paid)}</p>
      <p>Tiền bằng chữ trên XML · <strong>${esc(v.amountWords)}</strong></p>
      <p>Hãy đối chiếu với chứng từ của bên bán. Xác nhận sẽ ghi sổ theo VND và đóng các việc chờ của cùng tệp, giữ nguyên XML.</p>
      <label>Căn cứ xác nhận VND<textarea id="vndNote" rows="2" maxlength="1000" placeholder="Ghi nguồn đã đối chiếu"></textarea></label>
      <label class="row"><input type="checkbox" id="vndVerified"> Tôi đã kiểm tra và xác nhận đơn vị là VND</label>
      ${btn("confirmVnd:"+d.id+":"+d.version,"Ghi nhận hóa đơn bằng VND")}
      <p class="error" id="vndError" role="alert" hidden></p></section>`;
  }
  async function detail(id){
    const guard=++requestId,path=url()+"/"+id,bill=viewingBills();
    let d;
    try{d=await api(path,null,"GET",work.signal)}
    catch(e){if(guard===requestId){notify(e.message);await recheck()}return}
    if(guard!==requestId)return;
    const content=bill?billBody(d):`<div class="identity"><strong>${esc(d.reason)}</strong>
      ${d.mail?`<p>Người gửi · ${esc(d.mail.sender)}</p><p>Hộp thư · ${esc(d.mail.address)}</p>`:d.source?`<p>Nguồn · ${esc(d.source)}</p>`:""}
      <small>${d.mail?.receivedAt?"Nhận "+date(d.mail.receivedAt):d.createdAt?"Ghi nhận "+date(d.createdAt):"Chưa rõ ngày nhận"}</small></div>
      ${currencyReview(d)}
      <p>Kiểm tra thư gốc và yêu cầu bên bán bổ sung XML nếu cần. Đóng việc không tự tạo hóa đơn.</p>
      ${d.editable&&d.state==="Open"?`<div class="row wrap">${btn("draft","Đề nghị gửi lại XML","mail")}
        ${d.canRetry?btn("retryMail","Thử lại qua lượt quét","refresh"):""}</div>
        <div id="draft" class="identity" hidden><label>Nội dung để sao chép<textarea readonly rows="5">Kính gửi Quý đơn vị, vui lòng gửi lại tệp XML hóa đơn điện tử cho ${esc(company.name)} (MST ${esc(company.taxId)})${d.mail?.receivedAt?" theo thư nhận lúc "+date(d.mail.receivedAt):""}. Xin cảm ơn.</textarea></label>
        <small>Chưa gửi email. Kiểm tra người nhận và gửi từ hộp thư của bạn.</small>${btn("copyDraft","Sao chép nội dung","","link")}</div>
        ${d.canRetry?`<div class="info" id="retryConfirm" hidden>Quét cả hộp thư theo lịch thử lại và chính sách cổng hiện có. Các mục đủ điều kiện trong hàng đợi cũng sẽ được xử lý.
          ${btn("confirmRetry:"+d.id+":"+d.version,"Xác nhận quét","refresh")}</div>`:""}`:""}`;
    dialog(bill?"Hóa đơn "+d.number:"Thư cần xử lý",content+editor(d,bill)+changeLog(d),
      d.editable?(bill?"Lưu đối soát":"Lưu kết quả"):null,async (values,form)=>{
        if(!bill&&values.status==="Closed"&&!values.note.trim())throw Error("Hãy nhập kết quả trước khi đóng.");
        await api(path+(bill?"/review":""),{...values,due:values.due||null,version:d.version},"PATCH",work.signal);
        if(!form.isConnected)return;
        const y=scrollY;closeBox();await refresh();
        if($("book")){window.scrollTo(0,y);notify("Đã cập nhật.")}
      },true);
    if(!bill&&d.vnd){
      const clear=()=>{$("vndError").hidden=true};
      $("vndNote").oninput=clear;$("vndVerified").onchange=clear;
    }
    box.classList.add("drawer");box.scrollTop=0;
  }
  async function download(path,name,form){
    const signal=work.signal;
    const res=await fetch("/api/v2"+path,{signal});
    if(!res.ok)throw Error((await res.json().catch(()=>null))||"Không tải được tệp. Kiểm tra quyền truy cập hoặc tạo lại tệp.");
    const blob=await res.blob();
    if(signal.aborted||!form.isConnected)return;
    const a=document.createElement("a");a.href=URL.createObjectURL(blob);a.download=name;
    document.body.append(a);a.click();a.remove();
    setTimeout(()=>URL.revokeObjectURL(a.href),30000);
  }
  function exportBox(){
    const original=data,filter=criteria(),base=scope();
    const choices={filtered:"Theo bộ lọc · tất cả các trang",company:"Toàn công ty · bỏ bộ lọc"};
    if(original.boxes.length>1)choices.mailbox="Theo hộp thư · bỏ bộ lọc";
    let current,sequence=0;
    dialog("Xuất Excel",`<h3>${esc(company.name)} · ${esc(company.taxId)}</h3>`+
      optionsField("scope","Phạm vi xuất",choices,"filtered")+
      (choices.mailbox?`<div id="mailChoice" hidden>${optionsField("mailboxId","Hộp thư",Object.fromEntries(original.boxes.map(x=>[x.id,x.address+" · "+x.kind])),"")}</div>`:"")+
      '<div class="identity" id="estimate" aria-live="polite"></div><p>Hai sheet <b>Hóa đơn</b> và <b>Hàng hóa</b> được sắp theo ngày lập tăng dần. Tệp có nhiều loại tiền được tách thành từng sổ trong ZIP.</p>',
      "Tải tệp Excel",async (_,form)=>{
        if(!current)return;
        const job=await api(base+"/exports",current,"POST",work.signal);
        if(!form.isConnected)return;
        await download(base+"/exports/"+job.id+"/file",job.filename,form);
        if(form.isConnected){closeBox();notify("Đã xuất "+job.bills+" hóa đơn · "+job.lines+" dòng hàng.")}
      });
    const form=$("edit"),btnSave=form.querySelector("[type=submit]"),out=$("estimate");
    async function estimate(){
      const seq=++sequence,type=form.elements.scope.value;
      current=null;btnSave.disabled=true;out.textContent="Đang đối chiếu…";
      if($("mailChoice"))$("mailChoice").hidden=type!=="mailbox";
      const mailboxId=type==="mailbox"?form.elements.mailboxId.value:null;
      try{
        const d=type==="filtered"?original:await api(base+"/invoices?"+params(mailboxId?{mailboxId}:{}),null,"GET",work.signal);
        if(!form.isConnected||seq!==sequence)return;
        out.innerHTML=`<strong>${d.total} hóa đơn · ${d.lines} dòng hàng</strong>${d.amounts.map(a=>`<p>${value(a.gross,a.currency)}</p>`).join("")}
          <small>Ngoài sổ công ty · ${d.pending} việc chờ · ${d.suspect} bản nghi trùng${d.quarantine==null?"":" · "+d.quarantine+" mục cách ly"}</small>`;
        current={scope:type,stamp:d.stamp,mailboxId,filter:type==="filtered"?filter:null};
        btnSave.disabled=!d.total;btnSave.textContent=d.amounts.length>1?"Tải tệp .zip":"Tải tệp .xlsx";
      }catch(e){if(seq===sequence)out.textContent=e.message}
    }
    form.onchange=estimate;estimate();
  }
  async function action(raw){
    const [,op,id]=raw.split(":");
    if(!views.includes(view))return;
    if(op==="filters"&&data)return filters();
    if(op==="clear"){
      const saved=size;reset();size=saved;work=new AbortController();if(!viewingBills())tab="Open";
      $("query").value="";return firstPage();
    }
    if(op==="tab"){tab=id;return firstPage()}
    if(op==="sort"){sort=id;return firstPage()}
    if(op==="page"){page=Number(id);await refresh();$("bookTabs")?.scrollIntoView({block:"nearest"});return}
    if(op==="detail")return detail(id);
    if(op==="xml"){
      const form=$("edit");
      try{await download(url()+"/"+id+"/xml","HoaDon-"+id+".xml",form)}
      catch(e){const p=form.querySelector(".error");p.hidden=false;p.textContent=e.message;p.scrollIntoView({block:"nearest"})}
      return;
    }
    if(op==="draft"){
      $("draft").hidden=!$("draft").hidden;
      if(!$("draft").hidden)$("draft").querySelector("textarea").select();
      return;
    }
    if(op==="copyDraft"){
      const field=$("draft").querySelector("textarea");field.select();
      if(navigator.clipboard)await navigator.clipboard.writeText(field.value);
      else if(!document.execCommand("copy"))return;
      if(field.isConnected)$("draft").querySelector("button").textContent="Đã sao chép";
      return;
    }
    if(op==="retryMail"){$("retryConfirm").hidden=false;return}
    if(op==="confirmVnd"&&!viewingBills()){
      const note=$("vndNote").value.trim(),out=$("vndError"),form=$("edit");
      if(!note||!$("vndVerified").checked){
        out.textContent="Ghi căn cứ đối chiếu và đánh dấu xác nhận VND trước khi ghi sổ.";out.hidden=false;return;
      }
      const trigger=out.parentElement.querySelector("button");
      trigger.disabled=true;
      try{
        await api(url()+"/"+id+"/confirm-vnd",{version:Number(raw.split(":")[3]),confirm:true,note},"POST",work.signal);
        if(!form.isConnected)return;
        closeBox();await refresh();notify("Đã ghi nhận hóa đơn bằng VND. XML gốc được giữ nguyên.");
      }catch(e){if(out.isConnected){trigger.disabled=false;out.hidden=false;out.textContent=e.message}}
      return;
    }
    if(op==="confirmRetry"&&me.systemAdmin){
      const el=$("retryConfirm"),trigger=el.querySelector("button");
      trigger.disabled=true;
      try{
        await api(url()+"/"+id+"/retry?version="+raw.split(":")[3],{},"POST",work.signal);
        el.textContent="Đã đưa lượt quét vào hàng đợi. Xem kết quả tại Lịch sử quét.";
      }catch(e){el.textContent=e.message}
      return;
    }
    if(op==="queue")return show("tasks");
    if(op==="export"&&data?.editable)return exportBox();
    if(op==="scan"&&me.systemAdmin){
      const mail=data.boxes.find(x=>x.kind==="IMAP");
      await api("/admin/mailboxes/"+mail.id+"/scan",{},"POST",work.signal);
      notify("Đã đưa vào hàng đợi. Xem kết quả tại Lịch sử quét.");return;
    }
    if(op==="reload")return refresh();
  }
  return {open,views,reset,action,stats,reviews};
})();
