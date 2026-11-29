import assert from "node:assert/strict";
import test from "node:test";
import { draftDigest, parseDraft } from "../src/data/dpp/draftLink.ts";
import { anchorFor, anchoredProduct } from "../src/data/dpp/anchor.ts";
import { publicSampleOrigin } from "../src/data/publicSampleOrigin.ts";

test("the private QR is opaque and changes with the product, source, revision and receipt", async () => {
  const base = ["doc", 2, "fingerprint", "SYN-21"];
  const token = await draftDigest(...base);
  assert.match(token, /^[0-9a-f]{64}$/);
  assert.equal(await draftDigest(...base), token);
  for (const [i, value] of ["another", 3, "new-fingerprint", "SYN-22"].entries()) {
    const changed = [...base]; changed[i] = value;
    assert.notEqual(await draftDigest(...changed), token);
  }
  const q = `draft=${token}&projectionVersion=2`;
  assert.deepEqual(parseDraft(q), { token, version: 2 });
  for (const bad of [q+"&rowKey=x", q+"&draft="+token, q.replace("=2","=0"), q.replace("=2","=1.5"), q.replace(token,"SYN-21")])
    assert.equal(parseDraft(bad), undefined);
});

test("a private product is selected only from a matching native row and receipt", () => {
  const row = {kind:"material",scopeKey:"SYN-21",locator:{kind:"cells",sheet:"SYN-21",row:2},fields:[
    {field:"partId", status:"candidate", literal:"PIN", evidence:[{}]}]};
  const a = anchorFor("doc", row);
  assert.ok(a);
  const products = [{id:"SYN-21", rows:[{part:"PIN",source:{documentId:"doc",where:"SYN-21 row 2"}}]}];
  assert.equal(anchoredProduct(products,a), products[0]);
  assert.equal(anchoredProduct(products,{...a,row:3}),undefined);
  assert.equal(anchoredProduct(products,{...a,documentId:"other"}),undefined);
  assert.equal(anchorFor("doc",{...row,scopeKey:"SYN-22"}),undefined);
  assert.equal(anchorFor("doc",{...row,fields:[...row.fields,{...row.fields[0],literal:"CAP"}]}),undefined);
});

test("only the fixed public example may use an explicitly configured HTTPS origin", () => {
  const local="http://127.0.0.1:8083/", sample="EX-100";
  assert.equal(publicSampleOrigin("https://example.org",sample,sample,local),"https://example.org/");
  assert.equal(publicSampleOrigin("https://example.org","private",sample,local),local);
  for (const config of [undefined,"http://example.org","https://a@b.test","https://b.test/foo","https://b.test/?a=1","/"])
    assert.equal(publicSampleOrigin(config,sample,sample,local),local);
});
