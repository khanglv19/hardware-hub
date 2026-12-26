import { useEffect } from "react";

let unsaved = 0;

/** Có form đang sửa dở thì hỏi lại trước khi rời trang. */
export const confirmLeave = () => unsaved === 0 || window.confirm("Bạn đang nhập dở và chưa lưu. Rời trang này sẽ mất phần vừa nhập. Vẫn rời đi?");

export function useUnsavedWarning(dirty: boolean) {
  useEffect(() => {
    if (!dirty) return;
    const warn = (event: BeforeUnloadEvent) => event.preventDefault();
    unsaved++;
    window.addEventListener("beforeunload", warn);
    return () => {
      unsaved--;
      window.removeEventListener("beforeunload", warn);
    };
  }, [dirty]);
}
