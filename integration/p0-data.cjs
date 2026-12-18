// Synthetic companies only. No files, account settings or network calls.
const alpha = "alpha@example.org", beta = "beta@example.org";
const companies = {
  A: {mst:"0000000001", mail:alpha, name:"Đơn vị A"},
  B: {mst:"0000000002-001", mail:beta, name:"Đơn vị B"}
};

// Same line counts, rates and prices as the offline HTML. Status is test metadata only.
function invoice(i) {
  const extra = i >= 46;
  const vendor = (i * 7) % 10, tax = i % 4 === 1 ? 10 : 8;
  const prices = [1190000,2350000,860000,9580000,360000,750000,80000,1260000,225000,780000];
  const items = Array.from({length:i < 29 ? 2 : 1}, (_,k)=>{
    const j = (vendor + 2*k) % 10, qty = 1 + (i*3+k) % 5;
    return {code:"00"+j, name:j === 0 ? "=Mẫu thử" : "Sản phẩm "+j, qty, price:prices[j], amount:qty*prices[j], tax};
  });
  const net = items.reduce((total,x)=>total+x.amount,0), vat = Math.round(net*tax/100);
  return {
    number:extra ? "0000999" : String(69910-i*17).padStart(7,"0"),
    date:extra ? "2026-09-30" : new Date(Date.UTC(2026,11,17-Math.floor(i*1.51))).toISOString().slice(0,10),
    series:extra ? "1C26EXT" : "1C26T"+String.fromCharCode(65+vendor)+"L",
    seller:extra ? "=Mẫu bổ sung" : "Người bán "+vendor,
    sellerTax:"00000010"+String(extra ? i : vendor+1).padStart(2,"0"),
    buyer:companies.A, items, net, vat, total:net+vat, needs:!extra && i%10===3
  };
}
const all = Array.from({length:51},(_,i)=>invoice(i));
const demo = all.slice(0,46), subset = demo.filter(x=>x.needs);
const other = {...invoice(45),buyer:companies.B,number:"0000777",seller:"Chỉ B"};
function xml(r) {
  const lines = r.items.map((x,k)=>'<HHDVu><STT>'+(k+1)+'</STT><MHHDVu>'+x.code+'</MHHDVu><THHDVu>'+x.name+
    '</THHDVu><DVTinh>Cái</DVTinh><SLuong>'+x.qty+'</SLuong><DGia>'+x.price+'</DGia><ThTien>'+x.amount+
    '</ThTien><TSuat>'+x.tax+'%</TSuat></HHDVu>').join('');
  return '<HDon xmlns="urn:fixture"><DLHDon><TTChung><SHDon>'+r.number+'</SHDon><KHMSHDon>1</KHMSHDon><KHHDon>'+
    r.series.slice(1)+'</KHHDon><NLap>'+r.date+'</NLap><DVTTe>VND</DVTTe></TTChung><NDHDon><NBan><Ten>'+r.seller+
    '</Ten><MST>'+r.sellerTax+'</MST></NBan><NMua><Ten>'+r.buyer.name+'</Ten><MST>'+r.buyer.mst+
    '</MST></NMua><DSHHDVu>'+lines+'</DSHHDVu><TToan><TgTCThue>'+r.net+'</TgTCThue><TgTThue>'+r.vat+
    '</TgTThue><TgTTTBSo>'+r.total+'</TgTTTBSo></TToan></NDHDon></DLHDon></HDon>';
}
function mail(box,id,bills) {
  const parts = bills.flatMap((r,k)=>["--invoice-test","Content-Type: application/xml",
    'Content-Disposition: attachment; filename="bill'+k+'.xml"', "Content-Transfer-Encoding: base64","",
    Buffer.from(xml(r)).toString("base64").match(/.{1,76}/g).join("\r\n")]);
  return ["From: billing@example.org","To: "+box,"Subject: Invoice "+id,
    "Date: Fri, 18 Dec 2026 12:00:00 +0700","Message-Id: <"+id+"@example.org>",
    'MIME-Version: 1.0','Content-Type: multipart/mixed; boundary=invoice-test',"",
    "--invoice-test","Content-Type: text/plain","","Fixture",...parts,"--invoice-test--",""].join("\r\n");
}
function messages(box,reset) {
  if(box===alpha) {
    // One letter with two XMLs, a forwarded copy, then 32 letters with no invoice.
    const result = [mail(box,"double",all.slice(0,2)),mail(box,"forward",[all[0]]),
      ...all.slice(2).map((r,i)=>mail(box,"a"+i,[r])),
      ...Array.from({length:32},(_,i)=>mail(box,"pending"+i,[]))];
    // Reuse UIDs after changing UIDVALIDITY. The second invoice disappears from IMAP only.
    return reset ? result.slice(1) : result;
  }
  if(box===beta) return [mail(box,"only-b",[other]),...(reset ? [mail(box,"wrong-buyer",[all[0]])] : [])];
  return [];
}
module.exports = {alpha,beta,companies,all,demo,subset,other,messages,xml,mail};
