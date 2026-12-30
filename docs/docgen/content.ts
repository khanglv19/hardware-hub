/** Ráp các mục của tài liệu theo thứ tự đọc. */
import type { Block } from "./lib.ts";
import { architecture, technology } from "./parts/architecture.ts";
import { business } from "./parts/business.ts";
import { api, database } from "./parts/data.ts";
import { future } from "./parts/future.ts";
import { guide } from "./parts/guide.ts";
import { intro } from "./parts/intro.ts";
import { operations } from "./parts/operations.ts";
import { requirements } from "./parts/requirements.ts";
import { screens } from "./parts/screens.ts";
import { security } from "./parts/security.ts";
import { testing } from "./parts/testing.ts";
import { checkDictionary } from "./schema.ts";

checkDictionary();
export const content: Block[] = [
  intro, business, requirements, architecture, technology, database, api, screens, operations, guide, security, testing, future,
].flatMap((part) => part());
