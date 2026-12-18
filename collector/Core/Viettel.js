({op,arg,panel})=>{
  // Descriptors, not coordinates. Only whitelisted controls may be clicked.
  const visible=e=>!!e&&e.getClientRects().length>0&&getComputedStyle(e).visibility!=='hidden';
  const all=(s,root=document)=>Array.from(root.querySelectorAll(s)).filter(visible);
  const only=a=>a.length===1?a[0]:null;
  const norm=t=>(t||'').normalize().replace(/\s+/g,' ').trim().replace(/hoá/g,'hóa').replace(/Hoá/g,'Hóa');
  const text=e=>norm(e?.innerText||e?.textContent);
  const title=e=>norm(e.getAttribute('aria-label')||e.title||text(e));
  const value=e=>norm(e?.selectedOptions?.[0]?.text||e?.value||e?.innerText);
  const enabled=e=>e&&!(e.disabled||e.getAttribute("aria-disabled")==="true"||e.classList.contains('disabled'))?e:null;
  const find=(rx,base=document,inline=false)=>enabled(only(all('button,a,[role=button],[role=tab],[role=menuitem],input[type=button]',base)
      .filter(e=>(inline||!e.closest('tr,[role=row]'))&&rx.test(title(e)||e.value||''))));
  const names={
    supplier:/^(Nhà cung cấp|Doanh nghiệp|Đơn vị đang hoạt động|Đơn vị phát hành)$/i,
    tax:/^(Mã số thuế \(NCC\)|MST \(NCC\)|MST người bán|Mã số thuế nhà cung cấp|MST đơn vị)$/i,
    from:/^Từ ngày( lập| hóa đơn)?$/i,to:/^Đến ngày( lập| hóa đơn)?$/i,form:/^Mẫu( số)?( hóa đơn)?$/i,
    series:/^(Seri|Serial|Ký hiệu|Dải)( hóa đơn)?$/i,file:/^Loại (file|tệp)( cần xuất)?$/i,
    low:/^Từ số( hóa đơn)?$/i,high:/^Đến số( hóa đơn)?$/i,
    number:/^Số hóa đơn$/i,kind:/^Hình thức hóa đơn$/i
  };
  const field=(key,scope=document)=>{
    const matches=all('input:not([type=password]):not([type=hidden]),select,[role=combobox],output',scope)
       .filter(e=>[e.getAttribute('aria-label'),e.placeholder,...Array.from(e.labels||[]).map(l=>Array.from(l.childNodes).filter(n=>n.nodeType===3).map(n=>n.textContent).join('')||text(l))].some(l=>names[key].test(norm(l).replace(/\s*[:* ]+$/,''))));
    if(matches.length)return only(matches);
    const lab=only(all('label,.control-label',scope).filter(l=>names[key].test(text(l).replace(/\s*[:* ]+$/,''))));
    if(!lab)return null;
    const base=lab.closest('.form-group,.form-field,.field')||lab.parentElement;
    return only(all('input:not([type=password]):not([type=hidden]),select,[role=combobox],output',base));
  };
  if(op==='guard'){
    if(all('input[type=password],input[autocomplete=one-time-code],iframe[src*="captcha"]').length||
      all('[role=alert],.alert-danger,.toast-error,h1,h2,.error-message,[role=dialog]').some(e=>/không có quyền|từ chối truy cập|hết phiên|hết hạn đăng nhập|phiên đăng nhập.*hết|giới hạn truy cập|không cho phép tự động|truy cập quá nhiều|đăng nhập lại|too many requests/i.test(text(e))))return 'stop';
    const found=[];
    for(const e of all('header,[role=banner],.current-company,.company-info,.taxpayer,[aria-label="Đơn vị đang hoạt động"],[aria-label="Doanh nghiệp hiện tại"]')){
      const s=text(e); if(s.length>320)continue;
      const id=[...s.matchAll(/(?:MST|Mã số thuế)\s*:?\s*(\d{10}(?:-\d{3})?)(?![\d-])/ig)];
      if(id.length>1)return 'stop';
      const company=norm(s.replace(/(?:MST|Mã số thuế)\s*:?\s*\d{10}(?:-\d{3})?/ig,''));
      if(id.length===1&&/[A-Za-zÀ-ỹ]/.test(company))found.push([id[0][1],company]);
    }
    const nc=value(field("supplier")),mst=value(field("tax"));
    if(mst && /^\d{10}(-\d{3})?$/.test(mst) && nc && nc!=="Tất cả")found.push([mst,nc]);
    if(new Set(found.map(x=>x[0])).size>1)return 'stop';
    return found.length?found[0].join('|'):'';
  }
  if(op==='busy')return all('[aria-busy=true],.loading-overlay,.k-loading-mask,.loading-mask').length>0;
  if(op==='issued')return all('h1,h2,h3,[role=heading],.page-title,[aria-selected=true],.breadcrumb .active').some(e=>/^Hóa đơn đã phát hành$/i.test(text(e)));
  if(op==='request'){
    const messages=all('[role=alert],[role=status],.toast,.notification').map(text);
    const ids=messages.map(s=>s.match(/(?:mã yêu cầu|mã tác vụ|mã tải)\s*[:#]?\s*([\w-]{3,64})/i)?.[1]).filter(Boolean);
    if(ids.length===1)return ids[0];
    return ids.length||messages.some(s=>/đang xử lý|đã tiếp nhận|đang tạo tệp/i.test(s))?'?':'';
  }
  const actions={issuedLink:/^Hóa đơn đã phát hành$/i,manage:/^Quản lý hóa đơn$/i,utilities:/^Tiện ích$/i,
    multi:/^Tải nhiều hóa đơn$/i,archive:/^Lưu trữ$/i,search:/^(Tìm kiếm|Lọc|Áp dụng)$/i,
    next:/^(Trang sau|Trang tiếp theo|Next page|Next)$/i,first:/^(Trang đầu|Trang đầu tiên|First page|First)$/i,
    download:/^(Tải XML|Tải file XML|Tải về|Tải ZIP|Tải xuống XML)$/i,offline:/^Tải về offline$/i,
    history:/^Lịch sử tải hóa đơn offline$/i,close:/^(Đóng|Quay lại danh sách)$/i};
  const dialogs=all('[role=dialog],.modal-content,.k-window-content,.p-dialog').filter(e=>!e.parentElement.closest('[role=dialog],.modal-content,.p-dialog'));
  const base=panel?only(dialogs):document;
  if(op==='dialog')return !!only(dialogs);
  if(!base)return null;
  if(op==='selectionAction')return all('button,a,[role=button],[role=menuitem]',base).some(e=>
    !e.closest('tr,[role=row]')&&(actions.download.test(title(e))||actions.offline.test(title(e))));
  if(op in actions)return find(actions[op],base);
  if(op==='field')return field(arg,base);
  if(op==='detailIdentity'){
     const fields=all('[aria-label],dd,td,span,strong',base).map(text);
     return fields.includes(arg.number)&&fields.includes(arg.day)&&(fields.includes(arg.form+arg.series)||(fields.includes(arg.form)&&fields.includes(arg.series)));
  }
  if(op==='chosen'){
     const n=all('span,div,strong,[role=status]',base).map(text).find(s=>/^Đã chọn\s*:?\s*[\d.,]+(?:\s*hóa đơn)?$/i.test(s));
     return n?Number(n.replace(/\D/g,'')):-1;
  }
  if(op==='criteria'){
    const r={};for(const k in names)r[k]=value(field(k,base));
    return r;
  }
  const tables=all('table,[role=grid]',base).filter(e=>panel||!e.closest('[role=dialog],.modal-content,.k-window-content,.p-dialog'));
  const header=tbl=>all('th,[role=columnheader]',tbl).map(text);
  const table=only(tables.filter(e=>header(e).some(h=>(op==='result'?/^(Mã yêu cầu|Mã tác vụ|Mã tải)$/i:/^(Số hóa đơn|Số HĐ)$/i).test(h))));
  if(!table)return null;
  const h=header(table);
  const rows=all('tbody tr,[role=row]',table).map(tr=>[tr,all('td,[role=gridcell]',tr)]).filter(pair=>pair[1].length);
  if(op==='result'){
    const match=rows.filter(([tr,c])=>{
      const get=re=>text(c[h.findIndex(v=>re.test(v))]);
      let time=get(/^(Thời gian yêu cầu|Thời gian tạo|Ngày yêu cầu)$/i);
      let a=time.match(/^(\d{2})\/(\d{2})\/(\d{4}) (\d{2}):(\d{2})(?::(\d{2}))?$/);
      const stamp=a?Date.UTC(+a[3],+a[2]-1,+a[1],+a[4]-7,+a[5],+(a[6]||0)):NaN;
      return get(/^(Mã yêu cầu|Mã tác vụ|Mã tải)$/i)===arg.id && Math.abs(stamp-arg.utc)<=180000 &&
       get(/^(MST|Mã số thuế|MST \(NCC\))$/i)===arg.tax && get(/^Ký hiệu$/i)===arg.series &&
       get(/^Mẫu( số| hóa đơn)?$/i)===arg.form && get(/^Từ ngày( lập)?$/i)===arg.from && get(/^Đến ngày( lập)?$/i)===arg.to &&
       /^(Thành công|Đã xử lý|Hoàn thành)$/i.test(get(/^Trạng thái$/i));
    });
    return match.length===1?find(/^(Tải về|Tải xuống|Tải XML)$/i,match[0][0],true):null;
  }
  const cols=[/^Mẫu( số)?( hóa đơn)?$/i,/^(Seri|Ký hiệu|Serial)( hóa đơn)?$/i,/^(Số hóa đơn|Số HĐ)$/i,/^(Ngày lập|Ngày hóa đơn|Ngày lập hóa đơn)$/i,
    /^(Trạng thái|Trạng thái phát hành|Trạng thái hóa đơn)$/i,/^(Trạng thái CQT|Phản hồi CQT|Trạng thái gửi CQT)$/i,
    /^(Hình thức hóa đơn|Loại hóa đơn|Loại chứng từ)$/i,/^(MST người bán|MST \(NCC\))$/i];
  const idx=cols.map(re=>h.findIndex(v=>re.test(v)));
  if(idx.slice(1,4).includes(-1)||cols.some(re=>h.filter(v=>re.test(v)).length>1))return null;
  const list=[];
  for(const [tr,c] of rows){
    if(c.length!==h.length)return null;
    const vals=idx.map(i=>text(c[i])),key=JSON.stringify(vals);
    const cb=only(all('input[type=checkbox],[role=checkbox]',tr));
    if(op==='box' && key===arg)return enabled(cb);
    if(op==='detail'&&key===arg)return find(/^Xem chi tiết$/i,tr,true);
    list.push({vals,box:!!cb,checked:!!(cb?.checked||cb?.getAttribute('aria-checked')==='true'),key});
  }
  if(op!=='grid')return null;
  const texts=all('.pagination,.pager,.total-count,.k-pager-info,span,div,[role=status]',base).map(text).filter(s=>s.length<=100);
  let totals=new Set(),limits=[];
  for(const s of texts){
    const mt=s.match(/^(?:Tổng(?: cộng| số)?(?: bản ghi| hóa đơn)?\s*:?\s*|(?:Hiển thị\s*)?\d[\d.,]*\s*[-–]\s*\d[\d.,]*\s*(?:\/|trên|của)\s*)([\d.,]+)(?:\s*(?:bản ghi|hóa đơn|dòng))?$/i);
    if(mt)totals.add(Number(mt[1].replace(/\D/g,'')));
    const ml=s.match(/(?:tối đa|giới hạn)\s*:?\s*([0-9]+)\s*(?:hóa đơn|bản ghi)/i);
    if(ml)limits.push(Number(ml[1]));
  }
  return {list,total:totals.size===1?[...totals][0]:-1,limit:limits.length?Math.min(...limits):1};
}
