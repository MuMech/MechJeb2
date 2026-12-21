// The page served under /ui, as MechJeb serves it (the mock's routing mirrors AgentServer.MountFor: a path under the prefix is a
// file of the page, served with no token; any other goes to the bridge, which wants the token).
import { test, expect, open, windowBox, todo } from "../fixtures.mjs";

test.use({ prefix: "/ui" });

test("/ui/ draws the windows", async ({ page, bridge, pageErrors }) => {
  await open(page, bridge, pageErrors);
  await expect(windowBox(page, "Test")).toBeVisible();
  expect(new URL(page.url()).pathname).toBe("/ui/");
});

// L6 (review-fable-four): /ui with no final slash serves index.html, whose relative style.css and app.js then resolve outside the
// mount (403): a blank page. The fix is in AgentServer (redirect to /ui/); this checks the mock, which mirrors AgentServer's
// routing: change the mock's fileFor with the fix.
test("L6: /ui without the final slash draws the windows too", async ({ page, bridge, pageErrors }) => {
  todo("L6");
  await open(page, bridge, pageErrors, { url: bridge.origin + "/ui" });
  await expect(windowBox(page, "Test")).toBeVisible();
});
