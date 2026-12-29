import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { api } from "@/lib/api";
import { useDebounced } from "@/lib/hooks";
import type { ProductItem } from "@/lib/types";
import { ErrorNote, SearchBox } from "./ui";

/** Gõ một phần tên hoặc mã rồi chọn mặt hàng trong danh sách hiện ra. */
export function ProductFinder({ onPick }: { onPick: (product: ProductItem) => void }) {
  const [search, setSearch] = useState("");
  const text = useDebounced(search.trim());
  const pick = (product: ProductItem) => {
    onPick(product);
    setSearch("");
  };
  // Máy quét gõ mã rồi gửi Enter ngay, chưa kịp hiện danh sách; tìm ra đúng một mặt hàng thì chọn luôn
  const scan = useMutation({
    mutationFn: (code: string) => api.get<ProductItem[]>("products", { search: code, take: 8 }),
    onSuccess: (items, code) => {
      const match = items.length === 1 ? items[0] : items.find((p) => p.code.toLowerCase() === code.toLowerCase());
      if (match) pick(match);
    },
  });
  const found = useQuery({ queryKey: ["products", { search: text, take: 8 }], queryFn: () => api.get<ProductItem[]>("products", { search: text, take: 8 }), enabled: text !== "" });
  return (
    <div
      className="space-y-2"
      onKeyDown={(e) => {
        if (e.key !== "Enter" || !(e.target instanceof HTMLInputElement)) return;
        e.preventDefault();
        if (search.trim() !== "") scan.mutate(search.trim());
      }}
    >
      <SearchBox label="Tìm hàng để thêm" value={search} onChange={setSearch} />
      <ErrorNote error={found.error ?? scan.error} />
      {text !== "" && found.data && (
        <ul className="glass-control overflow-hidden rounded-xl border border-line text-sm">
          {found.data.length === 0 && <li className="px-3 py-2 text-muted">Không tìm thấy mặt hàng nào.</li>}
          {found.data.map((p) => (
            <li key={p.id}>
              <button
                type="button"
                className="min-h-10 w-full px-3 py-2 text-left hover:bg-steel-wash"
                onClick={() => pick(p)}
              >
                <span className="text-muted">{p.code}</span> {p.name}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
