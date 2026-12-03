# CDC & Document QA

Nguồn: commit `97943a6cb0d09f79915788464aa36729c8089f58`. Nội dung tiếng Việt, dành cho walkthrough kỹ thuật.

## 1. CDC & Document QA

Tổng quan kiến trúc và hướng dẫn demo

- bm295/cdc
- Pipeline thay đổi dữ liệu và ứng dụng hỏi đáp tài liệu
- Bản đọc mã nguồn ngày 03/12/2026

Nguồn: [README.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/README.md)

---

## 2. Hai ứng dụng trong cùng repository

CDC đồng bộ dữ liệu khách hàng. Document QA khai thác tài liệu.

- CDC: MySQL, Debezium, Kafka và worker .NET 8 cập nhật bảng replica.
- Document QA: Python, SQLite và BM25, kèm chế độ AI tùy chọn.
- Hai ứng dụng triển khai độc lập. AI chưa truy vấn trực tiếp dữ liệu khách hàng của dashboard CDC.

Nguồn: [README.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/README.md), [docs/document-qa.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/document-qa.md)

---

## 3. Pipeline CDC

MySQL là nguồn dữ liệu chính

- MySQL customers → binlog → Debezium Connect
- Kafka topic → Cdc.Extensions → CustomerChangeHandler
- MySqlReplicaCustomerStore → customers_replica
- DemoWeb ghi dữ liệu nguồn, quan sát topic và đối chiếu replica qua các ranh giới runtime.

Nguồn: [docs/architecture.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/architecture.md), [docs/cdc-flow.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/cdc-flow.md)

---

## 4. Cdc.Extensions tách hạ tầng khỏi nghiệp vụ

Typed subscription và scope riêng cho từng lần xử lý

- KafkaConsumerLoop nhận thông điệp và điều phối retry.
- ChangeDispatcher chọn subscription theo topic, tạo dependency injection scope cho mỗi lần thử.
- DebeziumEnvelopeParser chuyển JSON envelope thành ChangeEvent<T>.
- Handler sở hữu nghiệp vụ theo bảng, store sở hữu truy cập MySQL.

Nguồn: [src/Cdc.Extensions/README.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/src/Cdc.Extensions/README.md), [src/Cdc.Extensions/Application/ChangeDispatcher.cs](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/src/Cdc.Extensions/Application/ChangeDispatcher.cs), [consumer/Program.cs](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/consumer/Program.cs)

---

## 5. Offset chỉ commit sau xử lý hoặc DLQ

Cửa sổ lỗi giữa transaction DB và commit Kafka vẫn tạo replay

- Thành công: dispatch, ghi replica, rồi store và commit offset.
- Lỗi tạm thời: retry theo MaxProcessingAttempts và RetryDelaySeconds.
- Hết retry: publish payload cùng metadata lỗi sang dead-letter topic, rồi commit.
- DLQ bị tắt hoặc publish thất bại: exception thoát ra, offset chưa commit ở đường xử lý này.

Nguồn: [src/Cdc.Extensions/Infrastructure/Kafka/KafkaConsumerLoop.cs](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/src/Cdc.Extensions/Infrastructure/Kafka/KafkaConsumerLoop.cs)

---

## 6. Checkpoint chặn sự kiện trùng và cũ

Thứ tự nguồn dùng binlog file, position và row index

- Một transaction khóa checkpoint bảng và khách hàng, so sánh vị trí, cập nhật dữ liệu cùng checkpoint.
- Checkpoint của bản ghi đã xóa vẫn tồn tại để chặn create cũ khi replay.
- Truncate dùng DELETE trong transaction và watermark bảng. Truncate đến muộn hơn luồng xử lý nhưng có vị trí cũ bị từ chối nếu có checkpoint khách hàng mới hơn.
- Khóa bảng tuần tự hóa ghi. MVP giả định một binlog lineage liên tục và full after image.

Nguồn: [consumer/Infrastructure/ReplicaDb/MySqlReplicaCustomerStore.cs](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/consumer/Infrastructure/ReplicaDb/MySqlReplicaCustomerStore.cs), [docs/reliable-cdc-projection.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/reliable-cdc-projection.md)

---

## 7. Demo CDC kiểm tra cả đường thành công và lỗi

Quan sát trạng thái nguồn, sự kiện và projection

- Tạo hoặc sửa khách hàng từ DemoWeb, xem thông điệp CDC rồi so sánh replica.
- Xóa bản ghi để quan sát dữ liệu before và tác động tại replica.
- Gửi poison event để quan sát retry và dead-letter.
- Khi phục hồi baseline, phối hợp snapshot, checkpoint và offset. Refresh replica riêng cùng offset cũ có thể gây lệch dữ liệu.

Nguồn: [docs/demo-web.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/demo-web.md), [docs/reliable-cdc-projection.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/reliable-cdc-projection.md)

---

## 8. Document QA truy xuất bằng BM25

Chế độ extractive chạy cục bộ, không cần API key

- Ingest Markdown hoặc text UTF-8, chia đoạn 180 từ và overlap 30 từ.
- SQLite lưu tài liệu và đoạn, thay thế tài liệu trong transaction.
- BM25 xếp hạng đoạn được phép truy cập. Answer ghép nguyên văn top-k và trả citation.
- Không có bằng chứng khớp thì abstain. Chưa có embeddings, PDF/OCR hoặc lịch sử hội thoại.

Nguồn: [document_qa/core.py](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/document_qa/core.py), [docs/document-qa.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/document-qa.md)

---

## 9. AI chỉ được gọi công cụ tìm kiếm đọc

POST /api/ai/ask bật khi cấu hình provider và model

- Truy xuất có phân quyền trước khi gọi provider. Không có kết quả thì từ chối ngay.
- Assistant cho phép search_documents trong tối đa ba vòng provider, tối đa ba tool call mỗi response.
- Model không có công cụ ghi tài liệu hoặc tự xác nhận mutation.
- Citation phản ánh các đoạn đã truy xuất, chưa đảm bảo mọi khẳng định của model có bằng chứng.

Nguồn: [document_qa/assistant.py](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/document_qa/assistant.py), [docs/document-qa.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/document-qa.md)

---

## 10. Policy bảo vệ thao tác tài liệu

Kiểm tra quyền trên từng lần truy xuất và thực thi

- Bearer identity do server cấu hình, scope và document_ids giới hạn truy cập trước xếp hạng.
- ToolRegistry kiểm tra schema input và output, từ chối field lạ.
- Mutation cần prepare và xác nhận người dùng, token ràng buộc subject, tool, tham số và hết hạn sau 120 giây.
- Rate limit và confirmation ở RAM. Audit SQLite tránh lưu nội dung tài liệu hoặc credential.

Nguồn: [document_qa/security.py](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/document_qa/security.py), [document_qa/tools.py](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/document_qa/tools.py), [docs/adr/0005-tool-action-security.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/adr/0005-tool-action-security.md)

---

## 11. Evaluation tách retrieval khỏi chất lượng AI

Các chỉ số hiện có chủ yếu đánh giá chế độ extractive

- Recall@k, precision@k và MRR đo khả năng truy xuất tài liệu liên quan.
- Token F1 là lexical proxy. Extractive integrity kiểm tra ghép citation, không đo semantic faithfulness.
- Gate mặc định: recall ≥ 0.65, MRR ≥ 0.65, integrity = 1, abstention accuracy ≥ 0.8.
- Benchmark đo p50/p95 HTTP và throughput. Không suy ra SLO từ smoke test hoặc gán chi phí bằng 0 cho chế độ AI.

Nguồn: [document_qa/evaluate.py](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/document_qa/evaluate.py), [docs/document-qa.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/document-qa.md), [docs/performance.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/performance.md)

---

## 12. CI phát hành image, chưa rollout production

Các gate kiểm tra trước khi publish Document QA

- Workflow chạy .NET tests, Python tests/evaluation và process integration.
- Image job kiểm tra lifecycle HTTP với container và persistent volume.
- Master push thành công publish image đã kiểm tra lên GHCR với tag commit SHA.
- Monitoring theo dõi từng lần gọi provider, usage và chi phí ước tính. Thiếu giá hoặc usage được ghi nhận riêng.

Nguồn: [.github/workflows/ci.yml](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/.github/workflows/ci.yml), [docs/ci-cd.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/ci-cd.md), [document_qa/monitoring.py](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/document_qa/monitoring.py)

---

## 13. Giới hạn quyết định bước tiếp theo

Đề xuất kỹ thuật dựa trên hiện trạng, chưa phải tính năng đã có

- CDC: kiểm chứng replay và rollback trên MySQL thật, diễn tập snapshot/offset đồng bộ và reconciliation khi DLQ.
- QA: mở rộng bộ đánh giá bằng paraphrase tiếng Việt, tài liệu mâu thuẫn và kiểm tra khẳng định của AI.
- Vận hành: bổ sung metrics/alerting và budget cap. Muốn nhiều instance cần store phân tán cho rate limit và confirmation.
- Triển khai: kiểm chứng failover/binlog lineage, quản lý secret và TLS trước khi mở truy cập từ xa.

Nguồn: [docs/reliable-cdc-projection.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/reliable-cdc-projection.md), [docs/document-qa.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/document-qa.md), [docs/ci-cd.md](https://github.com/bm295/cdc/blob/97943a6cb0d09f79915788464aa36729c8089f58/docs/ci-cd.md)

---
