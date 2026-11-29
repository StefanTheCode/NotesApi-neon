import { defineConfig } from "@neon/config/v1";

// The whole Neon backend in one file. Postgres is on by default.
export default defineConfig({
  auth: true,
  aiGateway: true,
  buckets: { attachments: {} },
  branch: (branch) => {
    if (branch.isDefault) return {};
    if (!branch.exists) return { ttl: "7d" }; // preview branches clean themselves up
    return {};
  },
});
