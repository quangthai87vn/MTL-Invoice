({op,value})=>{
 // Only return explicitly whitelisted display fields or a unique element handle.
 const visible=e=>!!e&&e.getClientRects().length>0&&getComputedStyle(e).visibility!=='hidden';
 const all=(selector,base=document)=>Array.from(base.querySelectorAll(selector)).filter(visible);
 const one=arr=>arr.length===1?arr[0]:null;
 const norm=s=>(s||'').normalize().replace(/\s+/g,' ').trim().replaceAll('Hoá','Hóa').replaceAll('hoá','hóa');
 const text=e=>norm(e?.innerText||e?.textContent);
 const label=e=>norm(e?.getAttribute('aria-label')||e?.title||text(e));
 const exact=(rx,base=document,sel='button,[role=button],a,[role=menuitem],[role=tab],li,[title],[aria-label],span,div')=>{
    const found=all(sel,base).filter(e=>rx.test(label(e))&&!e.closest('tr,[role=row]'));
    return one(found.filter(e=>!found.some(f=>f!==e&&e.contains(f))));
 };
 const denied=()=>all('[role=alert],.toast-error,.notice-error,.error-message,[role=dialog],h1,h2').some(e=>
    /không có quyền|hết phiên|hết hạn đăng nhập|phiên đăng nhập.*hết|tạm khóa|giới hạn truy cập|quá nhiều yêu cầu|không cho phép tự động|access denied|too many requests/i.test(text(e)));
 if(op==='guard'){
    if(denied()||all('input[type=password],input[autocomplete=one-time-code],iframe[src*="captcha"]').length)return 'stop';
    const candidates=all('[aria-label="Doanh nghiệp hiện tại"],[aria-label="Đơn vị đang sử dụng"],.current-company,.company-info,.company-name,.organization-info,.org-name,.company-header,[class*="companyName"],header,[role=banner],.user-info,.account-info,[role=dialog]');
    const found=new Map();
    for(const e of candidates){
      const v=norm([text(e),e.title].filter(Boolean).join(' '));
      if(v.length>450)continue;
      const ids=[...new Set([...v.matchAll(/(?:^|[^\d-])(\d{10}(?:-\d{3})?)(?![\d-])/g)].map(m=>m[1]))];
      const name=norm(v.replace(/mã số thuế|mst/ig,'').replace(/\d{10}(-\d{3})?/g,'').replace(/^[\s:–·|-]+|[\s:–·|-]+$/g,''));
      if(ids.length===1&&name.length>=2&&/[a-zA-ZÀ-ỹ]/.test(name))found.set(ids[0],name.slice(0,180));
    }
    if(found.size>1)return 'ambiguous';
    return found.size?[...found][0].join('|'):'';
 }
 if(op==='table')return !!all('th,[role=columnheader],.x-column-header').find(e=>/^(Số hóa đơn|Số HĐ|Số HĐĐT)$/i.test(text(e)));
 if(op==='menu')return exact(/^Hóa đơn$/i, document,'[role=menuitem],a,button,.menu-item');
 if(op==='normal'||op==='cash'){
    const rx=op==='cash'?/^(HĐ|Hóa đơn) từ máy tính tiền$/i:/^(Hóa đơn|Danh sách hóa đơn|Hóa đơn đã phát hành)$/i;
    const nav=one(all('nav,[role=navigation],.sidebar,.menu-left,aside'))||document;
    const sub=exact(rx,nav,'[role=menuitem]:not([aria-haspopup=true]),a:not([aria-haspopup=true]),button:not([aria-haspopup=true]),.sub-menu-item,.menu-item-child');
    return sub||exact(rx,nav);
 }
 const fields=(rx)=>{
    let c=all('input:not([type=password]):not([type=hidden]),select,[role=combobox]').filter(e=>
       [e.getAttribute('aria-label'),e.placeholder,...Array.from(e.labels||[]).map(text)].some(l=>rx.test(norm(l))));
    if(c.length)return one(c);
    const lab=exact(rx,document,'label,span,div');
    if(lab)for(let e=lab.parentElement;e;e=e.parentElement){
       c=all('input:not([type=password]):not([type=hidden]),select',e);
       if(c.length)return one(c);
    }
    return null;
 };
 if(op==='filter')return exact(/^(Lọc|Lọc hóa đơn|Bộ lọc)$/i);
 if(op==='apply')return exact(/^(Áp dụng|Áp dụng bộ lọc|Lấy dữ liệu|Tìm kiếm)$/i);
 if(op==='from')return fields(/^Từ ngày:?$/i);
 if(op==='to')return fields(/^Đến ngày:?$/i);
 if(op==='series')return fields(/^Ký hiệu:?$/i);
 if(op==='any')return exact(/^Tất cả$/i,document,'[role=option],li,.option,.x-boundlist-item');
 if(op==='unitText'){
    const f=fields(/^Đơn vị lập hóa đơn:?$/i);
    return f?norm(f?.selectedOptions?.[0]?.text||f?.value||f?.innerText||f?.parentElement?.innerText):'';
 }
 if(op==='seriesText'){
    const f=fields(/^Ký hiệu:?$/i);
    return norm(f?.selectedOptions?.[0]?.text||f?.value||f?.innerText||f?.parentElement?.innerText);
 }
 if(op==='narrow'){
    const visibleFilter=all('input:not([type=password])').filter(e=>e.value&&/^(Số hóa đơn từ số|Đến số|Tìm kiếm hóa đơn|Nhập số hóa đơn)/i.test(e.placeholder||e.getAttribute('aria-label')||''));
    return visibleFilter.length>0;
 }
 if(op==='range'){
    const from=fields(/^Từ ngày:?$/i),to=fields(/^Đến ngày:?$/i);
    if(from&&to)return [from.value,to.value];
    const ranges=all('div,span,label,[role=status]').map(text).filter(t=>t.length<95&&/^(Ngày HĐ|Ngày lập|Ngày hóa đơn)\s*:/i.test(t))
      .map(t=>t.match(/\d{2}\/\d{2}\/\d{4}/g)).filter(a=>a?.length===2);
    return ranges.length&&ranges.every(a=>String(a)===String(ranges[0]))?ranges[0]:[];
 }
 if(op==='busy')return all('[aria-busy=true],.loading-mask,.x-mask-msg,.loading-overlay').length>0;
 if(op==='next'||op==='first'){
    const e=exact(op==='next'?/^(Trang sau|Trang tiếp|Trang kế tiếp|Trang tiếp theo|Next page|Next)$/i:/^(Trang đầu|Trang đầu tiên|First page|First)$/i);
    return !e||e.disabled||e.getAttribute('aria-disabled')==='true'||e.classList.contains('disabled')?null:e;
 }
 if(op==='selection'){
    const match=all('span,div,strong,[role=status]').map(text).find(t=>/^Đã chọn\s*:?\s*[\d.,]+(?:\s*hóa đơn)?$/i.test(t));
    return match?Number(match.replace(/\D/g,'')):-1;
 }
 if(op==='download')return exact(/^(Tải hóa đơn|Tải hóa đơn đã phát hành|Tải XML|Tải hóa đơn dạng XML)$/i);
 if(op==='more')return exact(/^(Thêm|Khác|Thao tác khác|Chức năng khác|Tùy chọn khác|Xem thêm|More actions)$/i,document,'button,[role=button],[title]');
 if(op==='bell')return exact(/^(Thông báo|Thông báo hệ thống)$/i,document,'button,[role=button],[title]');
 if(op==='job'){
    const msg=all('[role=status],.toast,[role=alert],.notification-message').map(text).find(v=>/đang (tải|chuẩn bị|xử lý)|đã tiếp nhận/i.test(v));
    if(!msg)return '';
    return msg.match(/(?:mã yêu cầu|mã tác vụ|mã tải)\s*[:#]?\s*([A-Z0-9_-]{3,64})/i)?.[1]||'?';
 }
 if(op==='notice'||op==='failed'){
    if(!value||!/^[\w-]{3,64}$/.test(value))return null;
    const n=one(all('[role=listitem],.notification-item,.notice-item,.notification-list-item').filter(e=>
      new RegExp('(?:mã yêu cầu|mã tác vụ|mã tải)\\s*[:#]?\\s*'+value+'(?![\\w-])','i').test(text(e))));
    return n?exact(op==='failed'?/^Xem hóa đơn tải lỗi$/i:/^Tải xuống$/i,n):null;
 }
 if(op==='errors')return all('[role=dialog] tr,[role=dialog] [role=row]').map(r=>all('td,[role=cell]',r).map(text)
    .filter(s=>/^\d{1,24}$/.test(s))).flat().slice(0,100);
 const totalStrings=all('[role=status],.pagination,.pager,.total-count,.paging,.x-toolbar-text,span,div').map(text).filter(s=>s.length<=100);
 const counts=new Set();
 for(const t of totalStrings){
    const m=t.match(/^(?:Tổng(?: cộng| số)?(?: bản ghi| hóa đơn)?\s*:?\s*|(?:Hiển thị\s*)?\d[\d.,]*\s*[-–]\s*\d[\d.,]*\s*(?:\/|trên)\s*)([\d.,]+)(?:\s*(?:bản ghi|hóa đơn|dòng))?$/i);
    if(m)counts.add(Number(m[1].replace(/\D/g,'')));
 }
 const limit=totalStrings.map(t=>t.match(/tối đa\s+(\d+)\s+hóa đơn/i)).find(Boolean);
 const total=counts.size===1?[...counts][0]:-1;
 const rx=[/^(Số hóa đơn|Số HĐ|Số HĐĐT)$/i,/^Ký hiệu(?: hóa đơn)?$/i,/^(Ngày HĐ|Ngày lập|Ngày hóa đơn|Ngày lập hóa đơn)$/i,
 /^(Mẫu số|Mẫu số hóa đơn)$/i,/^(Trạng thái|Tình trạng|Trạng thái hóa đơn)$/i,/^(Thời gian phát hành|Ngày phát hành)$/i,/^(Mã tham chiếu|Mã tra cứu|Mã của CQT)$/i,/^(Loại hóa đơn|Loại chứng từ)$/i];
 let heads=all('th,[role=columnheader],.x-column-header').map(text);
 const col=rx.map(re=>heads.findIndex(t=>re.test(t)));
 if(col.slice(0,3).includes(-1)||rx.slice(0,3).some(re=>heads.filter(t=>re.test(t)).length!==1)||col[4]<0&&col[5]<0)return null;
 const rows=[];
 for(const tr of all('tbody tr,[role=row],.x-grid-item')){
    const c=all('td,[role=gridcell],[role=cell]',tr);
    if(!c.length)continue;
    if(c.length!==heads.length)return null;
    const get=i=>col[i]===-1?'':text(c[col[i]]);
    const box=one(all('input[type=checkbox],[role=checkbox],.x-grid-checkcolumn,.x-grid-row-checker',tr));
    const checked=!!(box?.checked||box?.getAttribute('aria-checked')==='true'||tr.getAttribute('aria-selected')==='true'||box?.classList.contains('x-grid-checkcolumn-checked'));
    const vals=col.map((_,i)=>get(i));
    if(op==='box'&&value===JSON.stringify(vals))return box;
    rows.push({vals,checked,token:JSON.stringify(vals)});
 }
 if(op==='box')return null;
 return {rows,total,limit:limit?Number(limit[1]):100};
}
