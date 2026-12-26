import { useEffect, useState } from "react";

/** Giá trị chậm lại một chút, để gõ tìm kiếm không gọi máy chủ ở từng phím. */
export function useDebounced<T>(value: T, delay = 250): T {
  const [settled, setSettled] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setSettled(value), delay);
    return () => clearTimeout(timer);
  }, [value, delay]);
  return settled;
}
