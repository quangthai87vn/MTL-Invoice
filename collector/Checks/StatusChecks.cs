using Collector;
using Microsoft.Playwright;
using Microsoft.Data.Sqlite;
using System.Text;

partial class Program
{
    static async Task CheckStatuses(string root,string html)
    {
        const string code="ABC0123456789012345678901234567890";
        var s=Viet with{Mode="Web",From=new(2026,5,12),To=new(2026,5,12)};
        var r=R(2) with{Source="viettel",Status="Hóa đơn thay thế",
            Web=new(true,1,1,"#C26TAA2","1/001","14:50:15","","","","","","","","","")};
        var bytes=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Xml(r,extra:"<TTHDLQuan><MCCQT>TRAP0000000</MCCQT></TTHDLQuan>"))
            .Replace("</DLHDon>","</DLHDon><MCCQT>"+code+"</MCCQT>"));
        Reader.Parse(bytes,out var p);Check(p.TaxCode==code,"direct sibling");
        Reader.Parse(Xml(r,extra:"<MCCQT>TRAP0000000</MCCQT>"),out p);Check(p.TaxCode=="","ignore nested");
        Reader.Parse(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("</MCCQT>","</MCCQT><MCCQT>BAD00000001</MCCQT>")),out p);
        Check(p.TaxCode==""&&p.TaxReason=="INVALID_MCCQT","ambiguous code");
        string at=DateTimeOffset.UtcNow.ToString("O");
        foreach(var (raw,label) in new[]{("Đã gửi","Đã gửi · Chưa rõ phản hồi"),("Chưa gửi","Chưa gửi"),
            ("CQT từ chối vì sai mẫu","CQT từ chối"),("CQT chấp nhận","CQT chấp nhận"),("Đã gửi, chờ phản hồi","Đã gửi · Chờ phản hồi")})
            Check(TaxFacts.Read(0,raw,"DOM",at) is var f&&f.Value==label&&f.Raw==raw,label);
        Check(TaxFacts.Read(0,"✓","DOM",at).Missing,"no color inference");
        string key,dir;
        using(var db=new Store(root)){
            dir=db.Root;
            var job=db.Start(s);
            var k=r with{Number="4",Series="K26TAX",Status="Đã phát hành",Web=null};
            db.Expect(job.Id,[r,k]);
            var expected=new[]{r,k}.ToDictionary(i=>i.Key);
            db.Receive(job,bytes,expected);db.Receive(job,Xml(k),expected);
            key=job.Id;
            db.State(key,"Đã đối chiếu","Viettel lọc theo ngày phát hành",true);
        }
        // Recreate the pre-upgrade schema in this temporary, synthetic test store only.
        using(var conn=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(dir,"collector.sqlite"),Pooling=false}.ToString())){
            conn.Open();using var cmd=conn.CreateCommand();cmd.CommandText="DROP TABLE vt_events";cmd.ExecuteNonQuery();
        }
        using(var db=new Store(root)){
            Check(Directory.GetFiles(dir,"pre-vt-*.sqlite").Length==1,"backup");
            var audit=db.AuditRun(db.Get(key));
            Check(audit.Verified==2&&audit.Good==1&&audit.Review==1&&audit.Items[1].Facts.Code.Value=="Không áp dụng","technical vs hold");
            Check(db.SaveXmlObservations(audit)==2&&db.SaveXmlObservations(audit)==0,"idempotence");
            Console.WriteLine("PASS MCCQT namespace, nested decoy, duplicate, non-coded type, backup, idempotence, verified vs business");
            await using var v=await Viettel.Simulate(html);
            await v.Page.EvaluateAsync("""
                ()=>{
                  document.querySelector('select').selectedIndex=1;
                  document.querySelectorAll('input')[2].value='12/05/2026';
                  document.querySelectorAll('ng-select')[2].outerHTML='<select id=sentChoice><option>Tất cả</option><option>Đã gửi</option><option>Chưa gửi</option></select>';
                  const header=document.querySelector('thead tr');
                  header.insertAdjacentHTML('afterbegin','<th>Chuyển đổi hóa đơn</th><th hidden>Gửi CQT</th><th>Kê khai thuế</th><th>Mã cơ quan thuế</th>');
                  header.insertAdjacentHTML('afterend','<tr class=sticky-header><th>Số hóa đơn</th></tr>');
                  const t=document.querySelector('tbody');
                  const controls=document.querySelector('.pagination');
                  controls.innerHTML='<li><a href="#" aria-label="First">««</a></li><li><a aria-label="Next" href="#">»</a></li>';
                  const buttons=controls.querySelectorAll('a');
                  const footer=document.querySelector('table').nextElementSibling;
                  let page=1;
                  window.paint=(n=0)=>{
                    const sent=document.querySelector('#sentChoice').value;
                    let ids=sent==='Tất cả'?[1,2]:sent==='Đã gửi'?[2]:[1];
                    page=n;
                    const number=ids[n];
                    footer.textContent='Bản ghi '+(n+1)+' - '+(n+1)+' trong số '+ids.length;
                    buttons[0].parentElement.className=n===0?'disabled':'';
                    buttons[1].parentElement.className=n+1===ids.length?'disabled':'';
                    const code=number===2?'XYZ1234567890123456789012345678901':'';
                    t.innerHTML='<tr><td><svg width=16 height=16><title>Chưa chuyển đổi</title></svg></td><td hidden>Đã gửi</td>'+
                      '<td><i id=mark style="display:inline-block;width:16px;height:18px">✓</i></td><td><img alt="'+code+'"></td><td><button onclick="other++">Ký</button></td>'+
                      '<td>1/001</td><td><div>#C26TAA'+number+'</div><div>12/05/2026 14:50:15</div></td><td><i style="color:gray">✓</i></td><td>Đã phát hành</td></tr>';
                    const mark=document.querySelector('#mark');
                    mark.onmouseenter=()=>{
                      let el=document.createElement('div');el.id='newtip';el.setAttribute('role','tooltip');el.textContent='Đã đánh dấu kê khai quý II';
                      mark.setAttribute('aria-describedby',el.id);document.body.appendChild(el);
                    };
                    mark.onmouseleave=()=>{mark.removeAttribute('aria-describedby');document.querySelector('#newtip')?.remove()};
                  };
                  document.body.insertAdjacentHTML('beforeend','<div role=tooltip>Đã gửi</div>');
                  buttons[0].onclick=()=>{paint();return false};
                  buttons[1].onclick=()=>{paint(page+1);return false};
                  document.querySelector('main button').onclick=()=>paint();
                  paint(1);
                }
                """);
            var result=await v.ReadStatuses(audit,null,default);
            var facts=result.Rows[r.Key];
            Check(result.Pages==2&&result.Extra==1&&result.Absent==1,"two pages exact keys");
            Check(facts.Sent.Value=="Đã gửi · Chưa rõ phản hồi"&&facts.Sent.Source=="Bộ lọc Viettel","fallback positive");
            Check(facts.Converted.Value=="Chưa chuyển đổi"&&facts.Declared.Value=="Đã đánh dấu"&&facts.Code.Value=="Có mã",
                "four fields "+facts.Converted.Label+" "+facts.Declared.Label+" "+facts.Code.Label);
            Check(db.SaveObservations(audit,result.Rows,result.At)==2&&db.SaveObservations(audit,result.Rows,result.At)==0,"dedup event");
            var apiRow=r with{Source="api",Date=default,Web=r.Web! with{Publication=false,Clock="12/05/2026"}};
            var target=audit.Items.Single(x=>x.Row.Key==r.Key);
            var apiAudit=audit with{Run=audit.Run with{Scope=s with{Mode="Api"}},Items=[target with{Entry=target.Entry with{Row=apiRow}}]};
            var supplement=await v.ReadStatuses(apiAudit,null,default);
            Check(supplement.Rows.Count==1&&supplement.Rows[r.Key].Portal is {Status:"Đã phát hành",Clock:"14:50:15"}&&
                supplement.Rows[r.Key].Sent.Value=="Đã gửi · Chưa rõ phản hồi","API exact status mapping");
            var other=apiRow with{Web=apiRow.Web! with{RawForm="1/099"}};
            var rejected=await v.ReadStatuses(apiAudit with{Items=[target with{Entry=target.Entry with{Row=other}}]},null,default);
            Check(rejected.Rows.Count==0&&rejected.Absent==1,"different full template must not be matched");
            Check(await v.Page.EvaluateAsync<bool>("sent===0&&other===0"),"no publication action");
            Console.WriteLine("PASS issued portal API + Web exact key, date, template and no side effects");
            using var cancel=new CancellationTokenSource();
            try{
                await v.ReadStatuses(audit,msg=>{if(msg.Contains("Đã gửi"))cancel.Cancel();},cancel.Token);
                throw new Exception("FAIL cancelled operation");
            }catch(OperationCanceledException){}
            Check(await v.Page.EvaluateAsync<bool>("document.querySelector('#sentChoice').value==='Tất cả'&&document.querySelector('tbody').innerText.includes('C26TAA2')&&sent===0&&other===0"),"cancel restore");
            Console.WriteLine("PASS reordered + hidden columns, sticky clone, delayed tooltip ownership, SVG, alt, grouped tax filter, cancel restores page 2, no downloads/actions");
            await using(var detail=await Viettel.Simulate(html)){
                await detail.Page.EvaluateAsync("""
                    ()=>{
                      document.querySelector('select').selectedIndex=1;
                      document.querySelectorAll('input')[2].value='12/05/2026';
                      document.querySelector('tbody button').title='Xem chi tiết hóa đơn';
                      document.querySelector('.modal-content').insertAdjacentHTML("beforeend",
                        '<p>Mã CQT: MOCK1234567890</p><p>Kê khai thuế: Chưa đánh dấu</p><p>Chuyển đổi: Đã chuyển đổi</p><p>Gửi CQT: CQT từ chối vì sai mẫu</p>');
                    }
                    """);
                var status=(await detail.ReadStatuses(audit,null,default)).Rows[r.Key];
                Check(status.Code.Raw=="MOCK1234567890"&&status.Sent.Value=="CQT từ chối"&&status.Converted.Value=="Đã chuyển đổi"
                    &&status.Declared.Value=="Chưa đánh dấu"&&await detail.Page.EvaluateAsync<bool>("!sent&&!other&&document.querySelector('section').hidden"),"detail facts");
                Console.WriteLine("PASS read-only authorized detail four fields, 0/4 to 4/4, no XML download");
            }
            await v.Page.EvaluateAsync("document.body.insertAdjacentHTML('afterbegin','<input type=password>')");
            await Block(()=>v.ReadStatuses(audit,null,default),"expired session status read");
            var failed=DateTimeOffset.UtcNow.ToString("O");
            db.SaveObservations(audit,new(){{r.Key,WebReading.Failed(failed,"READ_ERROR")}},failed);
        }
        using(var db=new Store(root)){
            var a=db.AuditRun(db.Get(key));var x=a.Items[0];var f=x.Facts;
            Check(f.Indexed&&f.Mismatch&&f.XmlCode==code&&f.Sent.Stale&&f.Converted.Stale&&f.History==3&&db.Rows(key)[0]==r,"reopen");
            Check(File.ReadAllBytes(db.Full(x.Entry.Path)).SequenceEqual(bytes)&&db.SaveXmlObservations(a)==0,"original retained");
            Console.WriteLine("PASS reopen SQLite, stale web facts, code mismatch, original scope and XML unchanged");
        }
    }
}
