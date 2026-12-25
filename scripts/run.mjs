// npm start      建置前端，由 .NET 在同一個 port 提供網頁和 API（和正式環境一樣）→ http://127.0.0.1:3240
// npm run dev    前後端都熱更新：網頁 http://127.0.0.1:3240、API http://127.0.0.1:5240
// npm test       後端測試、前端型別檢查、前端測試，同時跑
import { spawn } from "node:child_process";
import { cpSync, existsSync, rmSync } from "node:fs";
import { fileURLToPath } from "node:url";

const root = fileURLToPath(new URL("..", import.meta.url));
const web = `${root}web`;
const port = process.env.PORT ?? "3240";
const devEnv = { Auth__Mode: process.env.Auth__Mode ?? "DevSwitch", ASPNETCORE_ENVIRONMENT: "Development" };

const children = new Set();
const run = (command, { cwd = root, env = {} } = {}) =>
  new Promise((resolve) => {
    const child = spawn(command, { cwd, env: { ...process.env, ...env }, stdio: "inherit", shell: true });
    children.add(child);
    child.on("exit", (code) => { children.delete(child); resolve(code ?? 1); });
  });
const must = async (command, options) => { if (await run(command, options)) process.exit(1); };
for (const s of ["SIGINT", "SIGTERM"]) process.on(s, () => { for (const c of children) c.kill(); process.exit(0); });

const mode = process.argv[2];
if (!existsSync(`${web}/node_modules`)) await must("npm ci --no-audit --no-fund", { cwd: web });

if (mode === "start") {
  await must("npm run build", { cwd: web });
  rmSync(`${root}api/wwwroot`, { recursive: true, force: true });
  cpSync(`${web}/.output/public`, `${root}api/wwwroot`, { recursive: true });
  await must("dotnet build api -c Release --nologo -v q");
  console.log(`\n  表單流程：http://127.0.0.1:${port}\n`);
  process.exit(await run("dotnet run -c Release --no-build --no-launch-profile", { cwd: `${root}api`, env: { ...devEnv, ASPNETCORE_URLS: `http://127.0.0.1:${port}` } }));
} else if (mode === "dev") {
  console.log(`\n  網頁：http://127.0.0.1:3240　API：http://127.0.0.1:5240\n`);
  await Promise.race([
    run("dotnet watch run --no-hot-reload --no-launch-profile", { cwd: `${root}api`, env: { ...devEnv, ASPNETCORE_URLS: "http://127.0.0.1:5240" } }),
    run("npm run dev", { cwd: web }),
  ]);
  for (const c of children) c.kill();
} else if (mode === "test") {
  const codes = await Promise.all([run("dotnet test api.Tests --nologo -v q"), run("npm run typecheck", { cwd: web }), run("npm test", { cwd: web })]);
  process.exit(codes.some(Boolean) ? 1 : 0);
}
