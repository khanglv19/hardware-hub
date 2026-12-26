import { type ChildProcess, spawn } from "node:child_process";
import { mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { createServer, type Server } from "node:http";
import { type AddressInfo, createServer as createSocket } from "node:net";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { exportJWK, generateKeyPair, SignJWT } from "jose";
import ts from "typescript";

const ROOT = resolve(fileURLToPath(import.meta.url), "../..");
const WRANGLER = join(ROOT, "node_modules/wrangler/bin/wrangler.js");
export const AUDIENCE = "thu-nghiem";
export const INGEST_KEY = "khoa-gui-bao-cao-thu";

type Config = Record<string, unknown>;

async function freePort(): Promise<number> {
  const server = createSocket().listen(0, "127.0.0.1");
  await new Promise((done) => server.once("listening", done));
  const { port } = server.address() as AddressInfo;
  await new Promise((done) => server.close(done));
  return port;
}

/** Cấu hình thật, chỉ đổi mã CSDL, đường nối về cửa hàng và nơi cấp danh tính. */
async function config(name: string, change: Config): Promise<Config> {
  const file = `wrangler.${name}.jsonc`;
  const { config: parsed } = ts.parseConfigFileTextToJson(file, await readFile(join(ROOT, file), "utf8")) as { config: Config & { main: string } };
  const { $schema: _, ...rest } = parsed;
  return {
    ...rest,
    main: join(ROOT, parsed.main),
    d1_databases: [{ binding: "COPY", database_name: "hardwarehub-reports", database_id: "local", migrations_dir: join(ROOT, "migrations") }],
    ...change,
  };
}

export interface LocalCloud {
  gateway: string;
  ingest: string;
  /** Danh tính như Cloudflare Access cấp sau khi email được xác nhận. */
  identity(email: string, claims?: { audience?: string; expired?: boolean }): Promise<string>;
  stop(): Promise<void>;
}

/** Chạy cổng truy cập và nơi nhận bản sao ngay trên máy này, không cần tài khoản Cloudflare. */
export async function startLocalCloud(options: { shopUrl: string; owners: string; gatewayPort?: number; ingestPort?: number }): Promise<LocalCloud> {
  const folder = await mkdtemp(join(tmpdir(), "hardwarehub-cloud-"));
  const processes: ChildProcess[] = [];
  const { publicKey, privateKey } = await generateKeyPair("RS256");
  const keys: Server = createServer((_, response) => {
    void exportJWK(publicKey).then((jwk) => response.setHeader("Content-Type", "application/json").end(JSON.stringify({ keys: [{ ...jwk, kid: "1", alg: "RS256" }] })));
  }).listen(0, "127.0.0.1");
  await new Promise((done) => keys.once("listening", done));
  const team = `http://127.0.0.1:${(keys.address() as AddressInfo).port}`;

  const stop = async () => {
    keys.close();
    await Promise.all(processes.map((p) => (p.exitCode !== null ? null : new Promise((done) => p.once("exit", done).kill()))));
    await rm(folder, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 });
  };
  const write = async (name: string, content: Config) => {
    const path = join(folder, `${name}.json`);
    await writeFile(path, JSON.stringify(content));
    return path;
  };
  const wrangler = (args: string[]) => {
    const child = spawn(process.execPath, [WRANGLER, ...args], { cwd: folder, env: { ...process.env, CI: "1", WRANGLER_SEND_METRICS: "false" }, stdio: ["ignore", "pipe", "pipe"] });
    let output = "";
    for (const stream of [child.stdout, child.stderr]) stream.on("data", (chunk: Buffer) => (output += chunk.toString()));
    return { child, output: () => output };
  };
  const serve = async (configs: string[], port: number): Promise<string> => {
    const { child, output } = wrangler(["dev", ...configs.flatMap((c) => ["-c", c]), "--port", String(port), "--ip", "127.0.0.1", "--inspector-port", String(await freePort()), "--persist-to", folder]);
    processes.push(child);
    const address = `http://127.0.0.1:${port}`;
    for (let i = 0; i < 120; i++) {
      if (child.exitCode !== null) break;
      if (await fetch(address).then(() => true, () => false)) return address;
      await new Promise((done) => setTimeout(done, 250));
    }
    throw new Error(`Wrangler không chạy được:\n${output()}`);
  };

  try {
    const { vpc_services: _, assets, ...gatewayConfig } = await config("gateway", {});
    const gatewayFile = await write("gateway", {
      ...gatewayConfig,
      assets: { ...(assets as Config), directory: resolve(ROOT, "../web/out") },
      services: [{ binding: "SHOP", service: "shop-link" }],
      vars: { TEAM_DOMAIN: team, ACCESS_AUD: AUDIENCE, OWNER_EMAILS: options.owners },
      secrets: undefined,
    });
    const linkFile = await write("shop-link", { name: "shop-link", main: join(ROOT, "test/shop-link.ts"), compatibility_date: "2026-12-26", vars: { SHOP_URL: options.shopUrl } });
    const ingestFile = await write("ingest", { ...(await config("ingest", {})), vars: { INGEST_KEY }, secrets: undefined });

    const migrate = wrangler(["d1", "migrations", "apply", "COPY", "--local", "-c", ingestFile, "--persist-to", folder]);
    if ((await new Promise((done) => migrate.child.once("exit", done))) !== 0) throw new Error(`Không tạo được bảng:\n${migrate.output()}`);

    const [gateway, ingest] = await Promise.all([serve([gatewayFile, linkFile], options.gatewayPort ?? (await freePort())), serve([ingestFile], options.ingestPort ?? (await freePort()))]);
    return {
      gateway,
      ingest,
      identity: (email, claims) =>
        new SignJWT({ email }).setProtectedHeader({ alg: "RS256", kid: "1" }).setIssuer(team).setAudience(claims?.audience ?? AUDIENCE).setIssuedAt()
          .setExpirationTime(claims?.expired ? "-1h" : "8h").sign(privateKey),
      stop,
    };
  } catch (error) {
    await stop();
    throw error;
  }
}
