-- Mỗi phần báo cáo là một dòng JSON, bản mới thay trọn bản cũ.
CREATE TABLE copy_sections (
  key TEXT PRIMARY KEY,
  content TEXT NOT NULL
) STRICT;

-- Chỉ có một dòng: số liệu tính đến lúc nào và gồm những phần nào.
CREATE TABLE copy_manifest (
  id INTEGER PRIMARY KEY CHECK (id = 1),
  as_of TEXT NOT NULL,
  store_name TEXT NOT NULL,
  sections TEXT NOT NULL
) STRICT;
