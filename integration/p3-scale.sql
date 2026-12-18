-- Isolated Compose fixture only. Synthetic data for read-only list benchmarks.
DO $$
DECLARE
    owner uuid;
    doc uuid;
BEGIN
    SELECT "Id" INTO STRICT owner FROM "Companies" WHERE "TaxId"='0000000001';
    IF NOT EXISTS (SELECT 1 FROM "Mailboxes" WHERE "CompanyId"=owner AND "Host"='imap.test') OR
       (SELECT count(*) FROM "Invoices" WHERE "CompanyId"=owner)<>55 THEN
        RAISE EXCEPTION 'Expected isolated P3 data';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM "Events" WHERE "CompanyId"=owner AND "Action" LIKE '%filtered 46HD 75HH%') OR
       EXISTS (SELECT 1 FROM "Events" WHERE "Action" LIKE '%TestPrivateNote%') THEN RAISE EXCEPTION 'export audit failed'; END IF;
    UPDATE "Exports" SET "Expires"=now()-interval '1 second' WHERE "CompanyId"=owner;
    INSERT INTO "Documents" ("Id","CompanyId","Digest","Relative","Size","State","BuyerTax","Parser","CreatedAt")
    SELECT gen_random_uuid(),owner,upper(encode(sha256(int4send(g)),'hex')),'test/scale/'||g,0,'Accepted','0000000001','scale',now()
    FROM generate_series(1,10000) AS g;
    INSERT INTO "Invoices" ("Id","CompanyId","DocumentId","BusinessKey","IssueDate","Template","Series","Number","Seller",
       "SellerTaxId","Buyer","BuyerTaxId","Currency","Net","Vat","Gross","ArithmeticWarning","ReviewStatus","Version","Suspect")
    SELECT gen_random_uuid(),owner,"Id","Digest",'2026-12-01','1','C26XX',lpad(split_part("Relative",'/',3),8,'0'),
        'Scale','0000123456','A','0000000001','VND',5000,500,5500,false,'Pending',1,false FROM "Documents" WHERE "Parser"='scale';
    INSERT INTO "InvoiceItems" ("Id","CompanyId","InvoiceId","Position","LineNo","Code","Name","Unit","Quantity","Price","Amount","VatRate")
    SELECT gen_random_uuid(),owner,"Id",g,g::text,'S'||g,'Synthetic line '||g,'ea',1,1000,1000,'10%'
    FROM "Invoices" CROSS JOIN generate_series(1,5) AS g WHERE "Seller"='Scale';
    UPDATE "Companies" SET "Revision"="Revision"+1 WHERE "Id"=owner;
END $$;
ANALYZE "Invoices";
ANALYZE "InvoiceItems";
