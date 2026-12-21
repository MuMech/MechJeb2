// The page served under /ui, as MechJeb serves it (the mock's routing mirrors AgentServer.MountFor: a path under the prefix is a
// file of the page, served with no token; any other goes to the bridge, which wants the token).
import { test, expect, open, windowBox } from "../fixtures.mjs";

test.use({ prefix: "/ui" });

test("/ui/ draws the windows", async ({ page, bridge, pageErrors }) => {
  await open(page, bridge, pageErrors);
  await expect(windowBox(page, "Test")).toBeVisible();
  expect(new URL(page.url()).pathname).toBe("/ui/");
});

// L6 (review-fable-four): /ui with no final slash is redirected to /ui/, so the page's relative style.css and app.js resolve under
// the mount. The redirect is AgentServer's; the mock mirrors it (Spike 285 checks the real one in game).
test("L6: /ui without the final slash draws the windows too", async ({ page, bridge, pageErrors }) => {
  await open(page, bridge, pageErrors, { url: bridge.origin + "/ui" });
  await expect(windowBox(page, "Test")).toBeVisible();
});
