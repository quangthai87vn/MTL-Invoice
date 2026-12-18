const fs=require('node:fs'),crypto=require('node:crypto');
const {alpha,beta,xml,mail,all,other}=require('./p0-data.cjs');
const hash=b=>crypto.createHash('sha256').update(b).digest('hex').toUpperCase();
const source='/tmp/source';
// Small, uncompressed ZIP with a valid repeat and a malformed XML in the same attachment.
function archive(){
  const parts=[],directory=[];
  let offset=0;
  for(const [file,text] of [['valid.xml',xml(all[1])],['invalid.xml','<broken']]){
    const data=Buffer.from(text),name=Buffer.from(file),local=Buffer.alloc(30),central=Buffer.alloc(46);
    local.writeUInt32LE(0x04034b50);local.writeUInt16LE(20,4);
    local.writeUInt32LE(require("node:zlib").crc32(data),14);
    local.writeUInt32LE(data.length,18);local.writeUInt32LE(data.length,22);local.writeUInt16LE(name.length,26);
    central.writeUInt32LE(0x02014b50);central.writeUInt16LE(20,4);local.copy(central,6,4);
    central.writeUInt32LE(offset,42);
    parts.push(local,name,data);directory.push(central,name);
    offset+=local.length+name.length+data.length;
  }
  const end=Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50);end.writeUInt16LE(2,8);end.writeUInt16LE(2,10);
  end.writeUInt32LE(Buffer.concat(directory).length,12);end.writeUInt32LE(offset,16);
  return Buffer.concat([...parts,...directory,end]).toString('base64').match(/.{1,76}/g).join('\r\n');
}
function more(box,items){
  const link=mail(box,'link',[]).replace('Fixture','https://meinvoice.vn/tra-cuu/?sc=TestCodeOnly');
  if(box===alpha)return [...items,link];
  if(box===beta)return [...items,link,mail(beta,'missing',[{...other,buyer:{...other.buyer,mst:''}}])];
  if(box==='new@example.org')return [mail(box,'repeated',[]).replace('--invoice-test--',[
    '--invoice-test','Content-Type: application/zip','Content-Disposition: attachment; filename="mixed.zip"',
    'Content-Transfer-Encoding: base64','',archive(),'--invoice-test--'].join('\r\n'))];
  return items;
}
if(require.main===module){
  fs.cpSync('/data/invoices',source,{recursive:true});
  const write=(name,bytes)=>{fs.writeFileSync(source+'/'+name,bytes);return hash(bytes)};
  const extra={...all[0],number:'0000009'};
  const hashes=[
    write('repeat.xml',xml(all[0])),
    write('alternate1.xml',xml(extra)),
    write('alternate2.xml',xml({...extra,net:550,total:800})),
    write('currency.xml',xml({...extra,number:'0000010'}).replace('VND','USD')),
    write('incomplete.xml',xml({...extra,date:''})),
    write('bad.xml','<!DOCTYPE HDon><HDon />'),
    write('mismatch.xml',xml({...other,number:'0000111'})),
    'A'.repeat(64)
  ];
  write('.mtl-inbox-old@example.org.json',JSON.stringify(hashes));
  write('unowned.xml',xml({...other,number:'0000222'}));
  write('.mtl-inbox-corrupt@example.org.json','[null]');
  if(process.argv.includes('--xml')){
    const vnd=xml({...extra,number:'0005012',series:'1C26MAB',net:100,vat:8,total:108,
      items:[{code:'A',name:'Hàng thử',qty:1,price:100,amount:100,tax:8}]})
      .replace('<DVTTe>VND</DVTTe>','').replace('</TToan>','<TgTTTBChu>Một trăm lẻ tám đồng.</TgTTTBChu></TToan>');
    write('.mtl-inbox-vnd@example.org.json',JSON.stringify([write('vnd.xml',vnd),
      write('unknown.xml',vnd.replace('0005012','0005013').replace('đồng.','đô la.'))]));
  }
  if(process.argv.includes('--books')){
    const sample=xml({...extra,number:'0000017',total:3210001}).replace('8%','KCT').replace('8%','0%');
    write('.mtl-inbox-special@example.org.json',JSON.stringify([write('special.xml',sample)]));
  }
}
module.exports={more,hash};
