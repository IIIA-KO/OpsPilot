import { describe, expect, it } from "vitest";
import { logItem } from "../../test/investigation";
import { indentJson, lineOf, readableLog, titleOf, requestedSignal } from "./format";

describe("readableLog", () => {
  it.each([
    [
      'Error from orders: {"status":502,"message":"No \\"stock\\" left"}',
      'Error from orders: No "stock" left',
    ],
    [
      'Error from orders: {"message":"Request failed: upst',
      "Error from orders: Request failed: upst",
    ],
    [
      'Error from orders: {"message":"Cut in an escape \\u00',
      'Error from orders: {"message":"Cut in an escape \\u00',
    ],
    ['Error from orders: {"code":7}', 'Error from orders: {"code":7}'],
    ["Error from orders: plain text", "Error from orders: plain text"],
  ])("shows %s as %s", (summary, expected) => {
    expect(readableLog(summary)).toBe(expected);
  });
});

describe("titleOf and lineOf", () => {
  const log = (summary: string) => ({ ...logItem, summary });

  it("puts the service into the title and only the message below", () => {
    const item = log('Error from orders: {"message":"No stock: a from b: c"}');

    expect(titleOf(item)).toBe("Error log, orders");
    expect(lineOf(item)).toBe("No stock: a from b: c");
  });

  it("keeps a summary it does not know", () => {
    expect(titleOf(log("Something else"))).toBe("Error logs");
    expect(lineOf(log("Something else"))).toBe("Something else");
  });
});

describe("indentJson", () => {
  it("lays out JSON and leaves other text alone", () => {
    expect(indentJson('{"a":1}')).toBe('{\n  "a": 1\n}');
    expect(indentJson('{"a":')).toBe('{"a":');
    expect(indentJson("[INFO] started")).toBe("[INFO] started");
    expect(indentJson("42")).toBe("42");
    expect(indentJson('{"a":[],"b":[1,"x: {,}"]}')).toBe(
      '{\n  "a": [],\n  "b": [\n    1,\n    "x: {,}"\n  ]\n}',
    );
  });

  it("keeps long numbers and repeated names", () => {
    expect(indentJson('{"id":9007199254740993,"id":2}')).toBe(
      '{\n  "id": 9007199254740993,\n  "id": 2\n}',
    );
  });

  it("does not lay out deeply nested text", () => {
    const nested = "[".repeat(5000) + "]".repeat(5000);

    expect(indentJson(nested)).toBe(nested);
  });
});

describe("requestedSignal", () => {
  it.each([
    ["ErrorRate", "Error rate"],
    ["Logs", "Logs"],
    ["DropTables", "DropTables"],
    ["constructor", "constructor"],
  ])("shows %s as %s", (name, expected) => {
    expect(requestedSignal(name)).toBe(expected);
  });
});
