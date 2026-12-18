// Isolated, synthetic read-only IMAP fixture. No credentials are logged.
const tls=require('node:tls'), fs=require('node:fs');
const msg=(n,xml=true)=>{
  const bill='<HDon><DLHDon><TTChung><SHDon>000'+n+'</SHDon><KHMSHDon>1</KHMSHDon><KHHDon>C26TST</KHHDon><NLap>2026-02-0'+n+'</NLap></TTChung><NDHDon><NBan><Ten>Nhà cung cấp mẫu</Ten><MST>0000000001</MST></NBan><NMua><Ten>Bên mua mẫu</Ten></NMua><DSHHDVu><HHDVu><STT>1</STT><MHHDVu>ABC</MHHDVu><THHDVu>Máy in</THHDVu><SLuong>1</SLuong><DGia>100000</DGia><ThTien>100000</ThTien><TSuat>8%</TSuat></HHDVu></DSHHDVu><TToan><TgTCThue>100000</TgTCThue><TgTThue>8000</TgTThue><TgTTTBSo>108000</TgTTTBSo></TToan></NDHDon></DLHDon></HDon>';
  return ['From: billing@example.org','To: team@example.org','Subject: Invoice '+n,'Date: Tue, 10 Feb 2026 12:34:00 +0700','Message-Id: <test'+n+'@example.org>','MIME-Version: 1.0','Content-Type: multipart/mixed; boundary=xxyy','','--xxyy','Content-Type: text/plain','','Invoice',...(xml?['--xxyy','Content-Type: application/xml; name=bill.xml','Content-Disposition: attachment; filename=bill.xml','Content-Transfer-Encoding: base64','',Buffer.from(bill).toString('base64')]:[]),'--xxyy--',''].join('\r\n');
};
tls.createServer({key:fs.readFileSync('/data/key'),cert:fs.readFileSync('/data/ca.crt')},socket=>{
 const out=s=>socket.write(s+'\r\n');
 const trace=process.env.MTL_TEST_TRACE==='1';
 socket.setNoDelay(true);
 if(trace)console.log('IMAP TLS connected');
 const caps='IMAP4rev1 UIDPLUS';
 out('* OK [CAPABILITY '+caps+'] Test');
 let line='', messages=[], validity=100;
 socket.on('error',e=>{if(trace)console.log('IMAP error',e.code)});
 socket.on('data',bytes=>{
  line+=bytes.toString();
  while(line.includes('\r\n')){
    const end=line.indexOf('\r\n'),cmd=line.slice(0,end);
    line=line.slice(end+2);
    const [tag,action]=cmd.split(' ');
    if(trace && action!=='UID')console.log('IMAP',['CAPABILITY','LOGIN','LIST','EXAMINE','LOGOUT'].includes(action)?action:'other');
    const ok=()=>out(tag+' OK done');
    if(action==='LOGIN'){
      if(!cmd.includes('fixture-mail-secret')){out(tag+' NO login failed');continue}
      if(['p0','p2'].includes(process.env.MTL_TEST_SUITE)){
        const box=cmd.match(/[a-z]+@example\.org/)?.[0];
        if(!box || (box==='beta@example.org' && fs.existsSync('/data/fail-beta'))){
          out(tag+' NO fixture unavailable');continue;
        }
        const reset=fs.existsSync('/data/reset');
        validity=reset?101:100;
        messages=require('./p0-data.cjs').messages(box,reset);
        if(process.env.MTL_TEST_SUITE==='p2' && fs.existsSync('/data/second')){
          messages=require('./p2-data.cjs').more(box,messages);
        }
        ok();continue;
      }
      messages=cmd.includes('alpha@')?[msg(1),msg(2)]:cmd.includes('beta@')?[msg(1)]:[msg(3,false)];
      ok();continue;
    }
    if(action==='CAPABILITY')out('* CAPABILITY '+caps);
    else if(action==='LIST')out(cmd.endsWith(' ""')?'* LIST (\\Noselect) "/" ""':'* LIST (\\HasNoChildren) "/" "INBOX"');
    else if(action==='EXAMINE'){
      out('* FLAGS (\\Seen \\Deleted)');out('* '+messages.length+' EXISTS');out('* 0 RECENT');out('* OK [UIDVALIDITY '+validity+'] Valid');out('* OK [UIDNEXT '+(messages.length+1)+'] Next');out(tag+' OK [READ-ONLY] EXAMINE completed');continue;
    }
    else if(action==='UID'&&cmd.includes('SEARCH'))out(('* SEARCH '+messages.map((_,i)=>i+1).join(' ')).trim());
    else if(action==='UID'&&cmd.includes('FETCH')){
      if(cmd.includes('BODY.PEEK[]')){
        const uid=Number(cmd.split(' ')[3]),raw=messages[uid-1];
        out('* '+uid+' FETCH (UID '+uid+' BODY[] {'+Buffer.byteLength(raw)+'}');out(raw+')');
      } else if(cmd.includes('RFC822.SIZE')){
        const date=cmd.includes("INTERNALDATE")?' INTERNALDATE "18-Dec-2026 12:00:00 +0700"':'';
        messages.forEach((m,i)=>out('* '+(i+1)+' FETCH (UID '+(i+1)+date+' RFC822.SIZE '+Buffer.byteLength(m)+')'));
      } else {out(tag+' BAD unhandled FETCH');continue}
    }
    else if(action==='LOGOUT'){out('* BYE Done');ok();socket.end();continue;}
    else {out(tag+' BAD unhandled');continue}
    ok();
  }
 });
}).listen(993,'0.0.0.0',()=>fs.writeFileSync('/data/ready','yes'));
