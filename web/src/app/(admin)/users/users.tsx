"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { DataTable, RowButton } from "@/components/data-table";
import { ActionBar, Badge, Button, Checkbox, ErrorNote, PageHeader, Panel, Sheet, SuccessNote, TextField } from "@/components/ui";
import { api } from "@/lib/api";
import { SESSION_KEY, useCan, useSession } from "@/lib/session";
import type { Permission, UserAccount } from "@/lib/types";

export function Users() {
  const users = useQuery({ queryKey: ["users"], queryFn: () => api.get<UserAccount[]>("users") });
  const me = useSession().data;
  const [editing, setEditing] = useState<UserAccount | "new" | null>(null);
  const [saved, setSaved] = useState("");
  const open = (user: UserAccount | "new") => {
    setSaved("");
    setEditing(user);
  };
  return (
    <>
      <PageHeader title="Người dùng" description="Mỗi người một tài khoản, để nhật ký ghi đúng tên. Quyền áp dụng cho cả quầy và web.">
        <Button onClick={() => open("new")}>
          <Plus aria-hidden className="size-4" />
          Thêm người dùng
        </Button>
      </PageHeader>
      <div className="space-y-4">
        <SuccessNote>{saved && `Đã lưu tài khoản ${saved}.`}</SuccessNote>
        <Panel>
          <DataTable<UserAccount>
            label="Danh sách người dùng"
            rows={users.data}
            error={users.error}
            rowKey={(u) => u.id}
            empty="Chưa có người dùng nào."
            columns={[
              { header: "Tên", wrap: true, cell: (u) => <RowButton onClick={() => open(u)}>{u.displayName}</RowButton> },
              { header: "Tên đăng nhập", cell: (u) => u.username },
              { header: "Quyền", hideBelow: "sm", cell: (u) => (u.isAdmin ? "Quản trị, toàn quyền" : `${u.permissions.filter((p) => LABELS.has(p)).length} quyền`) },
              { header: "Tình trạng", cell: (u) => <Badge kind={u.isActive ? "good" : "neutral"}>{u.isActive ? "Đang dùng" : "Đã khóa"}</Badge> },
            ]}
          />
        </Panel>
      </div>
      {editing && (
        <UserSheet
          user={editing === "new" ? null : editing}
          iAmAdmin={users.data?.some((u) => u.id === me?.id && u.isAdmin) ?? false}
          onClose={() => setEditing(null)}
          onSaved={(name) => {
            setEditing(null);
            setSaved(name);
          }}
        />
      )}
    </>
  );
}

const groups: { title: string; items: [Permission, string][] }[] = [
  {
    title: "Tại quầy",
    items: [
      ["SellAtCounter", "Bán hàng"],
      ["SellOnCredit", "Bán ghi nợ"],
      ["ProcessReturns", "Nhận khách trả hàng"],
      ["ManageShift", "Kết toán, chi vặt"],
      ["ApproveOverCreditLimit", "Duyệt bán vượt hạn mức nợ"],
    ],
  },
  {
    title: "Hóa đơn và công nợ",
    items: [
      ["ViewInvoices", "Xem hóa đơn"],
      ["CancelCompletedInvoice", "Hủy hóa đơn đã bán"],
      ["CollectDebt", "Xem nợ, thu nợ khách"],
      ["WriteOffDebt", "Xóa nợ khách"],
      ["ManageCustomers", "Sửa khách hàng"],
    ],
  },
  {
    title: "Hàng hóa và kho",
    items: [
      ["ManageProducts", "Thêm, sửa hàng"],
      ["ChangePrices", "Sửa giá bán, khuyến mãi"],
      ["ReceiveGoods", "Nhập hàng, trả nợ nhà cung cấp"],
      ["ManageSuppliers", "Sửa nhà cung cấp"],
      ["AdjustStock", "Kiểm kho"],
      ["ApproveStockCount", "Duyệt phiếu kiểm kho"],
    ],
  },
  {
    title: "Quản lý và hệ thống",
    items: [
      ["ViewReports", "Xem báo cáo"],
      ["ViewCostAndProfit", "Xem giá vốn, tiền lãi"],
      ["ViewAuditLog", "Xem nhật ký, các ca bán hàng"],
      ["ImportData", "Nhập, xuất Excel"],
      ["ManageUsers", "Người dùng và phân quyền"],
      ["ManageBackup", "Sao lưu"],
      ["ManageSettings", "Cài đặt cửa hàng"],
    ],
  },
];
const LABELS = new Map(groups.flatMap((g) => g.items));

// Giống bảng phân quyền mẫu theo vai trò ở máy chủ (RolePermissions)
const presets: { role: string; label: string; permissions: Permission[] }[] = [
  { role: "Cashier", label: "Thu ngân", permissions: ["SellAtCounter", "SellOnCredit", "CollectDebt", "ManageShift", "ViewInvoices", "ProcessReturns"] },
  { role: "Warehouse", label: "Thủ kho", permissions: ["ReceiveGoods", "AdjustStock", "ManageSuppliers"] },
  {
    role: "Manager",
    label: "Quản lý",
    permissions: ["SellAtCounter", "SellOnCredit", "ManageProducts", "ChangePrices", "ReceiveGoods", "CollectDebt", "ManageShift", "AdjustStock", "ViewReports", "ImportData", "ViewInvoices", "ProcessReturns", "ManageCustomers", "ManageSuppliers"],
  },
];

function UserSheet({ user, iAmAdmin, onClose, onSaved }: { user: UserAccount | null; iAmAdmin: boolean; onClose: () => void; onSaved: (name: string) => void }) {
  const can = useCan();
  const queries = useQueryClient();
  const [initial] = useState(() => ({
    username: user?.username ?? "",
    displayName: user?.displayName ?? "",
    password: "",
    isActive: user?.isActive ?? true,
    isAdmin: user?.isAdmin ?? false,
    role: user?.roles.split(", ").find((r) => presets.some((p) => p.role === r)) ?? "Cashier",
    permissions: user ? (user.isAdmin ? [] : user.permissions) : presets[0].permissions.filter(can),
  }));
  const [form, setForm] = useState(initial);
  const set = (change: Partial<typeof form>) => setForm((f) => ({ ...f, ...change }));
  const locked = user?.isAdmin === true && !iAmAdmin;
  // Không cấp được quyền chính mình không có; quyền người kia đã có sẵn thì vẫn bỏ được
  const grantable = (p: Permission) => can(p) || initial.permissions.includes(p);

  const save = useMutation({
    mutationFn: () => {
      const { username, displayName, password, isActive, isAdmin, role, permissions } = form;
      const body = { username: username.trim(), displayName: displayName.trim(), roles: isAdmin ? "Owner" : role, isActive, password: password || null, permissions: isAdmin ? null : permissions };
      return user ? api.put(`users/${user.id}`, body) : api.post("users", body);
    },
    onSuccess: async () => {
      void queries.invalidateQueries({ queryKey: SESSION_KEY });
      await queries.invalidateQueries({ queryKey: ["users"] });
      onSaved(form.displayName.trim());
    },
  });

  return (
    <Sheet title={user ? user.displayName : "Thêm người dùng"} dirty={form !== initial && !save.isSuccess} onClose={onClose}>
      <form
        className="space-y-4"
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        {locked && <p className="text-sm text-muted">Chỉ quản trị mới sửa được tài khoản quản trị.</p>}
        <fieldset disabled={locked} className="space-y-4">
          <div className="grid gap-4 sm:grid-cols-2">
            <TextField label="Tên người dùng" hint="Hiện trên hóa đơn và nhật ký" required maxLength={100} value={form.displayName} onChange={(displayName) => set({ displayName })} />
            <TextField label="Tên đăng nhập" hint={user ? "Không đổi được sau khi tạo" : undefined} disabled={user !== null} required maxLength={50} autoComplete="off" autoCapitalize="none" value={form.username} onChange={(username) => set({ username })} />
            <TextField
              label={user ? "Đặt lại mật khẩu" : "Mật khẩu"}
              hint={user ? "Để trống thì giữ mật khẩu cũ" : "Ít nhất 6 ký tự. Người dùng tự đổi lại được"}
              type="password"
              autoComplete="new-password"
              minLength={6}
              required={user === null}
              value={form.password}
              onChange={(password) => set({ password })}
            />
          </div>
          <div>
            <Checkbox label="Đang dùng (bỏ chọn là khóa tài khoản)" checked={form.isActive} onChange={(isActive) => set({ isActive })} />
            {(iAmAdmin || form.isAdmin) && <Checkbox label="Quản trị, có mọi quyền" checked={form.isAdmin} onChange={(isAdmin) => set({ isAdmin })} />}
          </div>
          {!form.isAdmin && (
            <>
              <div>
                <p className="mb-2 text-sm font-medium">Chọn nhanh theo công việc</p>
                <div className="flex flex-wrap gap-2">
                  {presets.map((p) => (
                    <Button key={p.role} kind="secondary" onClick={() => set({ role: p.role, permissions: p.permissions.filter(grantable) })}>
                      {p.label}
                    </Button>
                  ))}
                </div>
              </div>
              <div className="grid gap-4 sm:grid-cols-2">
                {groups.map((g) => (
                  <fieldset key={g.title}>
                    <legend className="text-sm font-medium">{g.title}</legend>
                    {g.items.map(([permission, label]) => (
                      <Checkbox
                        key={permission}
                        label={label}
                        disabled={!grantable(permission)}
                        checked={form.permissions.includes(permission)}
                        onChange={(on) => set({ permissions: on ? [...form.permissions, permission] : form.permissions.filter((p) => p !== permission) })}
                      />
                    ))}
                  </fieldset>
                ))}
              </div>
            </>
          )}
        </fieldset>
        <ActionBar notes={<ErrorNote error={save.error} />}>
        <Button type="submit" disabled={locked || save.isPending || (!form.isAdmin && form.permissions.length === 0)}>
          {save.isPending ? "Đang lưu…" : "Lưu tài khoản"}
        </Button>
        {!form.isAdmin && form.permissions.length === 0 && <p className="text-muted">Chọn ít nhất một quyền để lưu được.</p>}
        </ActionBar>
      </form>
    </Sheet>
  );
}
