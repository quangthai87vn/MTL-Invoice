-- Only the disposable P2 fixture. Abort on any mismatch, never print secret fields.
DO $$
BEGIN
  IF (SELECT count(*) FROM "Invoices") <> 55 OR
     (SELECT count(*) FROM "Invoices" WHERE "Suspect") <> 2 OR
     (SELECT count(*) FROM "InvoiceItems" l JOIN "Invoices" i ON l."InvoiceId"=i."Id" WHERE NOT i."Suspect") <> 83
     THEN RAISE EXCEPTION 'ledger or line mismatch'; END IF;
  IF EXISTS (SELECT 1 FROM "Invoices" i JOIN "Companies" c ON i."CompanyId"=c."Id"
        WHERE i."BuyerTaxId"<>c."TaxId" OR i."ReviewStatus"<>'Pending') OR
     EXISTS (SELECT 1 FROM "Invoices" i JOIN "Documents" d ON i."DocumentId"=d."Id"
        WHERE i."CompanyId"<>d."CompanyId" OR d."State"<>'Accepted')
     THEN RAISE EXCEPTION 'wrong buyer or leaked quarantine'; END IF;
  IF (SELECT count(*) FROM "Mailboxes" WHERE "RetiredAt" IS NOT NULL AND "Secret"='')<>1 OR
     EXISTS(SELECT 1 FROM "Mailboxes" WHERE "Secret" LIKE '%fixture-mail%') OR
     EXISTS(SELECT 1 FROM "PortalJobs" WHERE "ProtectedUrl" LIKE '%TestCode%') OR
     (SELECT count(DISTINCT "CompanyId") FROM "PortalJobs")<>2 OR
     (SELECT count(*) FROM "PortalJobs")<>2 OR
     EXISTS(SELECT 1 FROM "PortalJobs" WHERE "Attempts">0)
     THEN RAISE EXCEPTION 'link policy or secret isolation'; END IF;
  IF (SELECT count(*) FROM "Receipts" WHERE "MapId" IS NOT NULL)<>59 OR
     EXISTS(SELECT 1 FROM "Receipts" WHERE "MapId" IS NOT NULL AND "ReceivedAt" IS NOT NULL) OR
     (SELECT count(*) FROM "Receipts" WHERE "MailboxId" IS NOT NULL AND "ReceivedAt"='2026-12-18 05:00:00+00')<>57 OR
     NOT EXISTS(SELECT "Digest" FROM "Documents" GROUP BY "Digest" HAVING count(DISTINCT "CompanyId")>1)
     THEN RAISE EXCEPTION 'delivery evidence or timestamps'; END IF;
END $$;
SELECT 'PASS durable ownership, delivery evidence, dates, scoped portal jobs and protected credentials';
