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
  // The issued-invoice screen shows the supplier and tax ID in one selected option.
  // Never inspect seller identity in a customer column or a list of available options.
  const original=e=>!e.closest('[aria-hidden=true],.sticky-header,.fixedHeader-floating,.fixed-header-clone,.k-grid-header-locked');
  const invoiceGrid=only(all('table#invoice-list,#invoice-list table').filter(original));
  const outside='table,[role=dialog],.modal-content,[role=option],.ng-option,.ng-dropdown-panel';
  const clean=t=>norm(t).replace(/[\u200b-\u200f\ufeff\uE000-\uF8FF]/g,'').trim();
  const labelText=e=>clean(text(e)).replace(/[\s*:]+$/,'');
  const precedes=(a,b)=>!!(a.compareDocumentPosition(b)&Node.DOCUMENT_POSITION_FOLLOWING);
  const issued=!!invoiceGrid&&(all('a,h1,h2,h3,[role=heading],.breadcrumb li,span,div,strong').some(e=>
    !e.closest(outside)&&/^(?:QUẢN LÝ|DANH SÁCH) HÓA ĐƠN ĐÃ PHÁT HÀNH$/i.test(clean(text(e))))||
    (location.pathname.replace(/\/$/,'')==='/invoice-management/invoice'&&
     all('th,[role=columnheader]',invoiceGrid).some(h=>/^Số hóa đơn$/i.test(labelText(h)))));
  // Flat Bootstrap rows can have several label + control pairs in one parent.
  // Bound each lookup to the next label, never to the first control on the page.
  let labels;
  const labelRe=/^(?:nhà cung cấp|doanh nghiệp|đơn vị (?:đang hoạt động|phát hành)|số hóa đơn|mẫu(?: số)?(?: hóa đơn)?|tìm kiếm theo|(?:từ|đến) ngày(?: lập| hóa đơn)?|trạng thái gửi CQT|TT gửi báo cáo 04SS)$/i;
  const controls=selector=>all(selector).filter(e=>!e.closest(outside)&&(!invoiceGrid||precedes(e,invoiceGrid)));
  const near=(label,selector)=>{
    labels??=controls('label,span,div,strong,b,p,small,dt,.control-label').filter(e=>labelRe.test(labelText(e)));
    const matches=labels.filter(e=>label.test(labelText(e)));
    const inputs=controls(selector);
    const found=new Set();
    for(const el of matches){
      const next=labels.find(e=>precedes(el,e)&&!el.contains(e)&&!label.test(labelText(e)));
      const candidates=inputs.filter(e=>precedes(el,e)&&(!next||precedes(e,next)));
      const top=candidates.filter(e=>!candidates.some(other=>other!==e&&other.contains(e)));
      if(top.length>1)return null;
      if(top.length)found.add(top[0]);
    }
    return only([...found]);
  };
  const pickSelector='ng-select,.ng-select,[role=listbox],.ng-select-container,.ng-value-label,.ng-value,select';
  const pickedOption=label=>{
    const field=near(label,pickSelector);
    if(!field||field.matches('.ng-select-opened,[aria-expanded=true]')||
        field.querySelector('[role=option],.ng-option,[aria-expanded=true]'))return null;
    if(field.tagName==='SELECT')return only([...field.selectedOptions]);
    const values=all('.ng-value-label',field);
    return values.length?only(values):field;
  };
  const dateInput=k=>near(names[k],'input[placeholder="dd/MM/yyyy" i]')||field(k);
  const byDate=()=>near(/^Tìm kiếm theo$/i,'select')||only(controls('select').filter(e=>/^Ngày (phát hành|tạo|lập)$/i.test(value(e))));
  const blank=v=>/^(-*\s*Lựa chọn\s*-*|Tất cả)?$/i.test(clean(v).replace(/^[×✕]\s*|\s*[×✕]$/g,''))?'':v;
  const blocked=()=>all('input[type=password],input[autocomplete=one-time-code],iframe[src*="captcha"]').length||
    all('[role=alert],.alert-danger,.toast-error,h1,h2,.error-message,[role=dialog],.modal-content').some(e=>/không có quyền|từ chối truy cập|hết phiên|hết hạn đăng nhập|phiên đăng nhập.*hết|giới hạn truy cập|không cho phép tự động|truy cập quá nhiều|đăng nhập lại|too many requests/i.test(text(e)));
  const dialogs=all('[role=dialog],.modal-content,.k-window-content,.p-dialog').filter(e=>!e.parentElement.closest('[role=dialog],.modal-content,.p-dialog'));
  const base=panel?only(dialogs):document;
  const busy=()=>all('[aria-busy=true],.loading-overlay,.k-loading-mask,.loading-mask').length>0;
  const supplierIdentity=()=>{
      const picked=pickedOption(names.supplier);
      if(!picked||picked.closest('[role=option],.ng-option'))return 'supplier';
      const selected=clean(text(picked)).replace(/^[×✕]\s*|\s*[×✕]$/g,'');
      const company=selected.match(/^(.+?)\s*\(\s*(?:MST|Mã số thuế)\s*:\s*(\d{10}(?:-\d{3})?)\s*\)$/i);
      if(!company||company[1].length>180||/MST\s*:|…|\.\.\./i.test(company[1]))return 'supplierTax';
      const name=norm(company[1]);
      // Confirm a second, independent rendering of the active company above the filters.
      // Its visible text may be a bare text node next to the account icon.
      const anchor=labels.find(e=>/^Nhà cung cấp$/i.test(labelText(e))&&precedes(e,picked))||picked;
      const sameName=s=>clean(s).toUpperCase()===name.toUpperCase();
      const inHeader=all('header,nav,[role=banner],span,a,strong,div,b,button,p,small,label,h1,h2,h3,h4,h5,h6,li,em,section').some(e=>
        precedes(e,anchor)&&!e.contains(picked)&&!e.closest(outside+',ng-select,[role=listbox],.ng-value,select,.ng-select')&&
        (sameName(text(e))||Array.from(e.childNodes).some(n=>n.nodeType===3&&sameName(n.nodeValue))));
      return inHeader?company[2]+'|'+name:'header';
  };
  if(op==='guard'){
    if(blocked())return 'stop';
    if(dialogs.some(d=>/Xem chi tiết hóa đơn/i.test(text(d))))return 'openDetail';
    if(issued)return supplierIdentity();
    if(invoiceGrid)return 'issuedHeading';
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
  if(op==='compact')return !!issued;
  if(op==='busy')return busy();
  if(op==='listRestored')return !blocked()&&!dialogs.length&&!busy()&&issued;
  if(op==='issued')return !!issued||all('h1,h2,h3,[role=heading],.page-title,[aria-selected=true],.breadcrumb .active').some(e=>/^Hóa đơn đã phát hành$/i.test(text(e)));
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
  // The issued grid may become inert, aria-hidden or disappear while the invoice
  // is rendered. Only a row opened from a verified page may use this operation.
  // Never infer seller identity from an arbitrary MST in the buyer or footer.
  if(op==='issuedDetail'||op==='issuedXml'||op==='issuedClose'){
    const check=()=>{
      if(blocked())return 'stop';
      if(!dialogs.length)return 'closed';
      if(!panel||!base)return 'ambiguous';
      if(busy()||!/Xem chi tiết hóa đơn/i.test(text(base)))return 'loading';
      const name=t=>clean(t).toUpperCase().replace(/[^\p{L}\p{N}]+/gu,' ').trim();
      // Check the underlying selection too whenever it is still rendered.
      if(issued||controls('label,span,div,strong,b,p,small,dt,.control-label').some(e=>names.supplier.test(labelText(e)))){
        const current=supplierIdentity();
        if(!current.startsWith(arg.tax+'|')||name(current.slice(arg.tax.length+1))!==name(arg.company))return 'supplier';
      }
      const frames=all('iframe',base);
      if(frames.length>1)return 'ambiguous';
      const frame=frames[0]?.contentDocument?.body;
      if(frames.length&&!frame)return 'loading';
      const s=clean([base.innerText,frame?.innerText].join(' '));
      const one=rx=>only([...s.matchAll(rx)]);
      const seller=one(/Đơn vị bán hàng\s*(?:\(Seller\)\s*)?:\s*([^:]{2,220}?)\s*Mã số thuế\s*(?:\(Tax code\)\s*)?:\s*(\d{10}(?:-\d{3})?)(?![\d-])/ig);
      if(!seller)return 'missingSeller';
      if(seller[2]!==arg.tax||name(seller[1])!==name(arg.company))return 'seller';
      const date=one(/Ngày\s*(?:\(date\)\s*)?(\d{1,2})\s*tháng\s*(?:\(month\)\s*)?(\d{1,2})\s*năm\s*(?:\(year\)\s*)?(\d{4})(?!\d)/ig);
      const serial=one(/Ký hiệu\s*(?:\(Serial\)\s*)?:\s*(\d{1,3}[CK]\d{2}[A-Z0-9]{3})(?![A-Z0-9])/ig);
      const num=one(/(?:^|\s)Số\s*(?:\(No\.?\)\s*)?:\s*(\d{1,24})(?!\d)/ig);
      if(!date||!num||!serial)return 'missingKey';
      if(serial[1].toUpperCase()!==arg.form+arg.series||num[1].replace(/^0+/,'')!==arg.number.replace(/^0+/,''))return 'key';
      // Publication date can differ from issue date. Validate the actual calendar date.
      const day=new Date(Date.UTC(+date[3],+date[2]-1,+date[1]));
      if(day.getUTCDate()!==+date[1]||day.getUTCMonth()+1!==+date[2]||day.getUTCFullYear()!==+date[3])return 'key';
      return 'ready';
    };
    const state=check();
    if(op==='issuedDetail')return state;
    if(state!=='ready')return null;
    if(op==='issuedClose'){
      const close=all('button,a,[role=button]',base).filter(e=>!e.closest('tr,[role=row]')&&actions.close.test(text(e)));
      return close.length?enabled(only(close)):find(actions.close,base);
    }
    // Resolve the XML control and verify its invoice in the same DOM evaluation.
    const xml=/^Tải (?:về |file |xuống )?XML$/i;
    return enabled(only(all('button,a,[role=button],input[type=button]',base).filter(e=>{
      const labels=[clean(e.innerText||e.value),clean(e.getAttribute('aria-label')),clean(e.title)].filter(Boolean);
      return !e.closest('tr,[role=row]')&&labels.length>0&&labels.every(t=>xml.test(t));
    })));
  }
  const titles=[/^(?:Trạng thái )?Gửi (?:CQT|cơ quan thuế)$/i,/^(?:Mã (?:của )?(?:CQT|cơ quan thuế)|MCCQT)$/i,/^(?:Trạng thái )?Kê khai(?: thuế)?$/i,/^(?:Trạng thái )?Chuyển đổi(?: hóa đơn)?$/i];
  const meaning=el=>{
    if(!el)return '';
    const labels=[el,...all('[aria-label],[alt],[title],[ngbtooltip],[data-original-title],[data-bs-original-title],[aria-labelledby]',el)]
      .flatMap(e=>[...['aria-label','alt','title','ngbtooltip','data-original-title','data-bs-original-title'].map(a=>clean(e.getAttribute(a))),
        ...norm(e.getAttribute('aria-labelledby')).split(' ').filter(Boolean).map(id=>clean(text(document.getElementById(id))))]);
    const svg=all('svg',el).flatMap(s=>Array.from(s.querySelectorAll('title')).map(t=>clean(t.textContent)));
    const distinct=[...new Set([...labels,...svg,clean(el.innerText)].filter(t=>/[a-zà-ỹ0-9]/i.test(t)&&!titles.some(re=>re.test(t))))];
    const longest=distinct.reduce((a,b)=>a.length>b.length?a:b,'');
    if(distinct.length>1&&distinct.every(v=>longest.includes(v)))return longest;
    return distinct.length>1?'!AMBIGUOUS':only(distinct)||'';
  };
  if(op==='detailFacts'&&panel&&base){
    const parts=all('tr,dt,label,.form-group,.detail-row,p,div,span',base);
    return titles.map(re=>{
      let found=[];
      for(const part of parts){
        const label=labelText(part);
        if(re.test(label)){
          const next=part.nextElementSibling;
          if(visible(next)&&!next.matches('button,a,input,select,[role=button]'))found.push(meaning(next));
        }else{
          const m=clean(text(part)).match(/^([^:]{3,35}):\s*([^:\n]{1,140})$/);
          if(m&&re.test(m[1]))found.push(m[2]);
        }
      }
      return only([...new Set(found.filter(Boolean))])||'';
    });
  }
  if(op==='dialog')return !!only(dialogs);
  if(!base)return null;
  if(op==='selectionAction')return all('button,a,[role=button],[role=menuitem]',base).some(e=>
    !e.closest('tr,[role=row]')&&(actions.download.test(title(e))||actions.offline.test(title(e))));
  if(issued&&!panel){
    if(op==='field'&&['from','to'].includes(arg))return dateInput(arg);
    if(op==='field'&&arg==='basis')return byDate();
    if(op==='search'||op==='utilities')return find(actions[op],document.querySelector('main')||document,false)||
      enabled(only(all('button').filter(e=>!e.closest('tr')&&actions[op].test(text(e)))));
    if(op==='first'||op==='next'){
      const buttons=all('.pagination a,.pagination button,ngb-pagination a,[role=navigation] a,nav a')
        .filter(e=>!e.closest(outside)&&precedes(invoiceGrid,e));
      const named=buttons.filter(e=>[e.getAttribute('aria-label'),e.title,text(e)].some(s=>actions[op].test(norm(s))));
      const double=buttons.some(e=>text(e)==='««');
      const arrow=op==='first'?(double?/^««$/:/^(«|‹‹|<<)$/):(double?/^»$/:/^(›|>)$/);
      const button=only(named.length?named:buttons.filter(e=>arrow.test(text(e))));
      return button?.closest('.disabled,[aria-disabled=true]')?null:enabled(button);
    }
    const sentLabel=/^Trạng thái gửi CQT$/i;
    const chooser=()=>near(sentLabel,'ng-select,.ng-select,select,[role=listbox]');
    if(op==='taxPicker')return chooser();
    if(op==='taxChoices'||op==='taxChoice'){
      const sel=chooser();
      if(!sel)return op==='taxChoices'?[]:null;
      let items=[];
      if(sel.tagName==='SELECT')items=Array.from(sel.options).filter(x=>!x.disabled);
      else{
        const input=sel.querySelector('input[aria-controls],input[aria-owns]');
        const target=input&&document.getElementById(input.getAttribute('aria-controls')||input.getAttribute('aria-owns'));
        if(sel.classList.contains('ng-select-opened')||sel.querySelector('[aria-expanded=true]'))
          items=all('.ng-option,[role=option]',target||sel).filter(x=>!x.matches('[aria-disabled=true],.ng-option-disabled'));
      }
      if(op==='taxChoices')return items.map(e=>clean(text(e)));
      return only(items.filter(e=>clean(text(e))===arg));
    }
    if(op==='criteria'){
      const form=pickedOption(names.form);
      const taxStatus=pickedOption(/^Trạng thái gửi CQT$/i);
      const report=near(/^TT gửi báo cáo 04SS$/i,'select');
      const number=near(names.number,'input[placeholder*="hoặc"]')||field('number');
      const checks={'số':number,'mẫu':form,'CQT':taxStatus,'04SS':report,'loại ngày':byDate(),'từ ngày':dateInput('from'),'đến ngày':dateInput('to')};
      const missing=Object.keys(checks).filter(k=>!checks[k]);
      if(controls('[aria-expanded=true]').some(e=>/^Tìm kiếm nâng cao$/i.test(labelText(e))))missing.push('đóng bộ lọc nâng cao');
      if(missing.length)return {basis:'?',missing:missing.join(', ')};
      return {from:value(dateInput('from')),to:value(dateInput('to')),basis:value(byDate()),
        number:value(number),form:blank(text(form)),kind:blank(text(taxStatus))||blank(value(report)),
        series:'',low:'',high:'',tax:'',sentLabel:clean(text(taxStatus)),report:blank(value(report))};
    }
  }
  if(op in actions)return find(actions[op],base);
  if(op==='field')return field(arg,base);
  if(op==='detailIdentity'){
     if(issued||arg.publication)return false;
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
  const tables=all('table,[role=grid]',base).filter(original).filter(e=>panel||!e.closest('[role=dialog],.modal-content,.k-window-content,.p-dialog'));
  const header=tbl=>{
    const lines=all('thead tr',tbl).filter(original).map(tr=>all(':scope > th,:scope > td',tr).map(e=>clean(text(e))));
    if(lines.length&&lines.every(l=>JSON.stringify(l)===JSON.stringify(lines[0])))return lines[0];
    return all('th,[role=columnheader]',tbl).filter(original).map(e=>clean(text(e)));
  };
  const table=issued&&!panel&&op!=='result'?invoiceGrid:only(tables.filter(e=>header(e).some(h=>(op==='result'?/^(Mã yêu cầu|Mã tác vụ|Mã tải)$/i:/^(Số hóa đơn|Số HĐ)$/i).test(h))));
  if(!table)return null;
  const h=header(table);
  const rows=all('tbody tr,[role=row]',table).filter(original).filter(tr=>!tr.closest('thead')&&tr.closest('table,[role=grid]')===table).map(tr=>[tr,all(':scope > td,:scope > [role=gridcell]',tr)]).filter(pair=>pair[1].length);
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
    /^(Trạng thái|Trạng thái phát hành|Trạng thái hóa đơn)$/i,/^(Trạng thái CQT|Phản hồi CQT)$/i,
    /^(Hình thức hóa đơn|Loại hóa đơn|Loại chứng từ)$/i,/^(MST người bán|MST \(NCC\))$/i];
  const idx=cols.map(re=>h.findIndex(v=>re.test(v)));
  const compact=issued&&table===invoiceGrid&&idx[1]<0&&idx[3]<0&&idx[0]>=0&&idx[2]>=0;
  if((!compact&&idx.slice(1,4).includes(-1))||cols.some(re=>h.filter(v=>re.test(v)).length>1))return null;
  if(issued&&!panel&&(!compact||idx[4]<0))return null;
  const sort=all('thead [aria-sort]',table).filter(e=>/^(ascending|descending)$/.test(e.getAttribute('aria-sort')))
    .map(e=>labelText(e)+' '+e.getAttribute('aria-sort')).join(', ');
  const list=[];
  let unknown=0;
  for(const [tr,c] of rows){
    if(c.length!==h.length){
      if(compact&&c.length===1&&/^(Không có (dữ liệu|bản ghi|hóa đơn)|Không tìm thấy dữ liệu)\.?$/i.test(clean(text(c[0]))))continue;
      return null;
    }
    const vals=idx.map(i=>text(c[i]));
    if(compact){
      const form=vals[0].match(/^(\d{1,3})(?:\/\d+)?$/);
      const displayed=Array.from(c[idx[2]].childNodes).filter(n=>n.nodeType===3||visible(n)).map(n=>n.nodeType===3?n.textContent:text(n)).join(' ');
      const id=clean(displayed).match(/^#?\s*([CK]\d{2}[A-Z0-9]{3})\s*(\d{1,24})\s+(\d{1,2}\/\d{1,2}\/\d{4})(?:\s+\d\d:\d\d(?::\d\d)?)?$/i);
      if(!form||!id){unknown++;continue;}
      if(!vals[4])return null;
      vals.splice(0,4,form[1],id[1].toUpperCase(),id[2],id[3]);
    }
    const cell=re=>only(c.filter((_,i)=>re.test(h[i])));
    const read=re=>clean(text(cell(re)));
    const buyer=read(/^(Tên )?(người mua|khách hàng)$/i);
    const company=buyer.match(/(?:Công ty|Đơn vị)\s*:\s*(.*?)(?=\s*(?:MST|Mã số thuế|Họ tên)\s*:|$)/i);
    const person=buyer.match(/Họ tên\s*:\s*(.*?)(?=\s*(?:MST|Mã số thuế|Công ty|Đơn vị)\s*:|$)/i);
    const evidence=[read(/^STT$/i),compact?clean(text(c[idx[2]])).split(/\d{1,2}\/\d{1,2}\/\d{4}/)[0].trim():vals[2],
      clean(text(c[idx[0]])),clean(text(c[idx[compact?2:3]])).match(/\d\d:\d\d(?::\d\d)?$/)?.[0]||'',
      company?.[1]||person?.[1]||(!company&&!person?buyer:''),
      read(/^(MST|Mã số thuế) (người mua|khách hàng)$/i)||buyer.match(/(?:MST|Mã số thuế)\s*:\s*([\d-]+)/i)?.[1]||'',
      ...[titles[0],titles[1],titles[3],titles[2],/^Báo cáo 04\/?SS$/i,/^Văn bản thỏa thuận$/i].map(rx=>meaning(cell(rx))),sort,
      read(/^(Loại tiền|Tiền tệ|Loại tiền tệ)$/i),read(/^(Tổng|Tiền|Tổng tiền) trước thuế$/i),
      read(/^(Tiền thuế|Thuế GTGT|Tổng tiền thuế)$/i),read(/^(Tổng tiền|Tổng thanh toán|Tổng tiền thanh toán)$/i)];
    const key=JSON.stringify([vals,evidence]);
    if(op==='statusTarget'&&key===arg.key){
      const td=cell(titles[arg.col]);
      if(!td||td.querySelector('input,select'))return null;
      return all('svg,img,i,[role=img],span',td).at(-1)||td;
    }
    const cb=only(all('input[type=checkbox],[role=checkbox]',tr));
    if(op==='box' && key===arg)return enabled(cb);
    if((op==='detail'||op==='readDetail')&&key===arg){
      if(!issued)return find(/^Xem chi tiết$/i,tr,true);
      const action=only(c.filter((_,i)=>/^Hành động$/i.test(h[i])));
      if(!compact||!action)return null;
      // Never guess by position or click the invoice-operations dropdown.
      const info=/^(?:Xem (?:chi tiết|thông tin)(?: hóa đơn)?|Chi tiết hóa đơn)$/i;
      const candidates=all('button,a,[role=button],.fa-info,.fa-info-circle',action)
        .map(e=>e.closest('button,a,[role=button]')||e)
        .filter(e=>{
          if(!action.contains(e)||e.closest('#subMenu,[aria-haspopup],.dropdown-toggle,[data-toggle=dropdown],.dropdown-menu'))return false;
          const desc=[title(e),text(e),e.getAttribute('ngbtooltip'),e.getAttribute('data-original-title')].map(norm).filter(Boolean);
          return desc.length?desc.every(v=>info.test(v)):op==='detail'&&!!(e.matches('.fa-info,.fa-info-circle')||e.querySelector('.fa-info,.fa-info-circle'));
        });
      return enabled(only([...new Set(candidates)]));
    }
    list.push({vals,evidence,box:!!cb,checked:!!(cb?.checked||cb?.getAttribute('aria-checked')==='true'),key});
  }
  if(op!=='grid')return null;
  const texts=all('.pagination,.pager,.total-count,.k-pager-info,span,div,[role=status]',base).map(text).filter(s=>s.length<=100);
  let totals=new Set(),limits=[];
  if(compact){
    const footer=Array.from(new Set(all('span,div,label,small,p,jhi-item-count,[role=status],.item-count').filter(e=>precedes(invoiceGrid,e)&&!e.closest(outside)).map(text).filter(s=>
      /^Bản ghi\s+[\d.,]+\s*[-–]\s*[\d.,]+\s+trong số\s+[\d.,]+$/i.test(s))));
    if(footer.length!==1)return null;
    const [start,end,total]=footer[0].match(/[\d.,]+/g).map(x=>Number(x.replace(/\D/g,'')));
    if(!total&&!list.length&&!unknown&&!end&&start<=1)return {list,total,limit:1,start:1};
    if(end>total||start>end||start<1)return null;
    if(end-start+1!==list.length+unknown)return {list:[],total,limit:1,start,loading:true};
    return {list,total,limit:1,start,unknown};
  }
  for(const s of texts){
    const mt=s.match(/^(?:Tổng(?: cộng| số)?(?: bản ghi| hóa đơn)?\s*:?\s*|(?:Hiển thị\s*)?\d[\d.,]*\s*[-–]\s*\d[\d.,]*\s*(?:\/|trên|của)\s*)([\d.,]+)(?:\s*(?:bản ghi|hóa đơn|dòng))?$/i);
    if(mt)totals.add(Number(mt[1].replace(/\D/g,'')));
    const ml=s.match(/(?:tối đa|giới hạn)\s*:?\s*([0-9]+)\s*(?:hóa đơn|bản ghi)/i);
    if(ml)limits.push(Number(ml[1]));
  }
  return {list,total:totals.size===1?[...totals][0]:-1,limit:limits.length?Math.min(...limits):1};
}
