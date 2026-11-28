/** Guard literal UI copy; fixture records, user content and OCR evidence are not translation inputs. */
import { readdirSync, readFileSync } from "node:fs";
import { createRequire } from "node:module";
import path from "node:path";
import { fileURLToPath } from "node:url";

const frontend = fileURLToPath(new URL("../../frontend/", import.meta.url));
const ts = createRequire(path.join(frontend, "package.json"))("typescript");
const visibleAttributes = new Set(["alt", "aria-label", "aria-description", "aria-valuetext", "data-label", "placeholder", "title"]);
const properNames = new Set(["Origin Vault"]);
const problems = [];

/** Collect React sources below directory; only rendered JSX and visible attributes are examined. */
function inspectDirectory(directory) {
  for (const entry of readdirSync(directory, { withFileTypes: true })) {
    const file = path.join(directory, entry.name);
    if (entry.isDirectory()) inspectDirectory(file);
    else if (entry.name.endsWith(".tsx")) inspectFile(file);
  }
}

/** Parse file with the frontend compiler so comments, CSS classes and protocol values are never matched. */
function inspectFile(file) {
  const ast = ts.createSourceFile(file, readFileSync(file, "utf8"), ts.ScriptTarget.Latest, true, ts.ScriptKind.TSX);
  /** Report a visible node when its literal text contains a word rather than punctuation or an icon. */
  function check(node, text) {
    const words = text.replace(/&[a-z0-9#]+;/gi, " ").trim();
    if (!/[\p{L}]{2}/u.test(words) || properNames.has(words)) return;
    const line = ast.getLineAndCharacterOfPosition(node.getStart(ast)).line + 1;
    problems.push(`${path.relative(frontend, file)}:${line}  ${words.replace(/\s+/g, " ").slice(0, 85)}`);
  }
  /** Visit node and its children, including literal expressions inside JSX text and attributes. */
  function visit(node) {
    if (ts.isJsxText(node)) check(node, node.text);
    if (ts.isJsxExpression(node) && node.expression && ts.isStringLiteralLike(node.expression) &&
        !ts.isJsxAttribute(node.parent)) check(node, node.expression.text);
    if (ts.isJsxAttribute(node) && visibleAttributes.has(node.name.getText(ast)) && node.initializer) {
      const value = ts.isJsxExpression(node.initializer) ? node.initializer.expression : node.initializer;
      if (value && ts.isStringLiteralLike(value)) check(node, value.text);
    }
    ts.forEachChild(node, visit);
  }
  visit(ast);
}

inspectDirectory(path.join(frontend, "src"));
if (problems.length) {
  console.error(`Move ${problems.length} static JSX labels into the UI catalogs:\n${problems.join("\n")}`);
  process.exitCode = 1;
} else console.log("PASS: static JSX labels and accessibility text use the UI catalogs.");
