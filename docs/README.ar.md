# VITALINK — نظام متابعة المؤشرات الحيوية عن بُعد

مشروع تخرج: منصة ويب لمتابعة المرضى عن بُعد، الأجهزة ترسل القراءات، والنظام يكتشف الحالات غير الطبيعية ويولّد تنبيهات للأطباء ومقدّمي الرعاية.

> **تنبيه مهم:** هذا نظام تجريبي لأغراض أكاديمية فقط. البيانات كلها وهمية (Synthetic)، وحدود الخطورة قيم مؤقتة غير مراجَعة طبياً (`UNREVIEWED_DEMO`). النظام لا يشخّص ولا يغني عن الطبيب، ولا توجد أي ادعاءات دقة.

---

## 1. المتطلبات (Prerequisites)

| المطلوب | الإصدار | ملاحظات |
|---|---|---|
| Windows | 10/11 | التطوير والاختبار تم على Windows؛ الكود نفسه يعمل على Linux/macOS |
| .NET SDK | **9.0** (وليس 8) | `dotnet --list-sdks` يجب أن يُظهر 9.x |
| SQL Server | 2022 (Developer/Express) | اسم المثيل الافتراضي في الإعدادات `localhost\SQL2022` |
| Node.js | 20 أو أحدث | لتشغيل الواجهة |
| Python | 3.11+ | اختياري — لخدمة الـ AI فقط |
| dotnet-ef | 9.x | `dotnet tool install --global dotnet-ef` |

---

## 2. هيكل المشروع

```
Vitalink.sln
src/
  Vitalink.Domain/          الكيانات والتعدادات (ERD v2) — بدون أي اعتماد على EF
  Vitalink.Application/     الخدمات والواجهات والـ DTOs (منطق الاستخدام)
  Vitalink.Infrastructure/  EF Core + SQL Server + الخدمات (Ingestion, Alerts, AI client)
  Vitalink.Api/             ASP.NET Core Web API (Controllers, JWT, Middleware)
tools/Vitalink.Simulator/   محاكي الأجهزة (7 سيناريوهات)
tests/Vitalink.Tests/       xUnit (وحدة + تكامل على SQL Server)
ai-service/                 خدمة FastAPI لكشف الشذوذ (اختيارية لكنها المسار الأساسي للتنبيه)
frontend/                   React + TypeScript + Vite (عربي RTL)
docs/                       التوثيق، ERD، خطة المراحل، دليل العرض والمناقشة
```

قاعدة البيانات: **15 جدولاً** مطابقة لـ ERD v2 (`docs/erd/`).

---

## 3. التشغيل خطوة بخطوة

### 3.1 استعادة الحزم وبناء الحل

```powershell
cd C:\Projects\Vitalink
dotnet restore
dotnet build
```

### 3.2 ضبط الأسرار (user-secrets) — لا تُكتب في أي ملف داخل git

```powershell
cd src\Vitalink.Api
dotnet user-secrets init

# مفتاح توقيع JWT (64 حرفاً عشوائياً على الأقل)
dotnet user-secrets set "Jwt:Key" "<ضع-هنا-مفتاحاً-عشوائياً-طويلاً>"

# سلسلة الاتصال بقاعدة البيانات
dotnet user-secrets set "ConnectionStrings:VitalinkDb" "Server=localhost\SQL2022;Database=VitalinkDb;Trusted_Connection=True;TrustServerCertificate=True;"

# كلمة مرور الحسابات التجريبية (تُستخدم عند إنشاء الحسابات في seed)
dotnet user-secrets set "Seed:DemoPassword" "Demo1234!"

# مفتاح إدخال القراءات من الأجهزة/المحاكي (يُرسل في الهيدر X-Api-Key)
dotnet user-secrets set "Ingestion:ApiKey" "<مفتاح-عشوائي>"

# مفتاح خدمة الـ AI (نفس القيمة تُوضع في ai-service/.env)
dotnet user-secrets set "Ai:ApiKey" "<نفس-مفتاح-الـ-AI>"
```

> إن كان اسم مثيل SQL Server عندك مختلفاً (مثل `localhost` أو `.\SQLEXPRESS`) غيّر قيمة `ConnectionStrings:VitalinkDb` فقط.

### 3.3 إنشاء قاعدة البيانات

```powershell
cd C:\Projects\Vitalink
dotnet ef database update --project src\Vitalink.Infrastructure --startup-project src\Vitalink.Api
```

### 3.4 تعبئة البيانات التجريبية

```powershell
dotnet run --project src\Vitalink.Api -- seed
```

هذا الأمر ينشئ الحسابات والمرضى والأجهزة وتاريخ قراءات حقيقي عبر نفس مسار الـ Ingestion (idempotent — تشغيله مرة أخرى لا يكرر البيانات).

### 3.5 تشغيل الـ API

```powershell
dotnet run --project src\Vitalink.Api
```

- https://localhost:7254 — الـ API (و Swagger على `/swagger` في بيئة Development)
- http://localhost:5039

### 3.6 تشغيل الواجهة

```powershell
cd frontend
npm install
npm run dev
```

الواجهة على http://localhost:5173 — بروكسي Vite يوجّه `/api` إلى `https://localhost:7254`.
لو غيّرت منفذ الـ API: `VITE_PROXY_TARGET` أو `VITE_API_BASE_URL`.

### 3.7 تشغيل خدمة الـ AI (اختياري — لكنها المسار الأساسي للتنبيه)

```powershell
cd ai-service
python -m venv .venv
.venv\Scripts\activate
pip install -r requirements.txt
copy .env.example .env    # ثم عدّل BACKEND_API_KEY و INTAKE_API_KEY
uvicorn app.main:create_app --factory --port 8000 --env-file .env
```

الاتجاه هنا مهم: خدمة الـ AI هي التي تستدعي الـ API (`POST /api/ai/assessments`)، والـ API لا يستدعيها. لذلك يجب أن يكون الـ API شغّالاً أولاً، وأن تحمل خدمة الـ AI المفتاح `BACKEND_API_KEY` = نفس قيمة `Ai:ApiKey`.
لو لم تكن خدمة الـ AI شغّالة، القراءات تصل للـ API مباشرة لكن لا تُفتح تنبيهات من الـ AI؛ بعد `AlertPolicy:AiSilenceFallbackSeconds` (60 ثانية) يعمل المسار الاحتياطي ويستخدم قواعد الحدود المؤقتة.

### 3.8 تشغيل المحاكي

```powershell
dotnet run --project tools\Vitalink.Simulator -- --api https://localhost:7254 --key <Ingestion:ApiKey> --device SIM-001 --scenario normal --interval 2
```

السيناريوهات: `normal | drift-warning | critical-spike | flapping | offline-replay | duplicate-storm | bad-data`
ولإرسال القراءات عبر خدمة الـ AI بدلاً من الـ API مباشرة:

```powershell
dotnet run --project tools\Vitalink.Simulator -- --via-ai http://localhost:8000 --ai-key <INTAKE_API_KEY> --scenario critical-spike
```

`--help` يعرض كل الخيارات (`--multi <n>` لتشغيل عدة أجهزة، `--readings <n>` للتوقف بعد عدد قراءات).

---

## 4. الحسابات التجريبية

كلمة المرور لكل الحسابات = قيمة `Seed:DemoPassword` التي ضبطتها.

| الدور | البريد |
|---|---|
| طبيب 1 | doctor1@vitalink.demo |
| طبيب 2 | doctor2@vitalink.demo |
| مريض 1 | patient1@vitalink.demo |
| مريض 2..8 | patient2@vitalink.demo … patient8@vitalink.demo |
| مقدّم رعاية 1 | caregiver1@vitalink.demo |
| مقدّم رعاية 2..3 | caregiver2@vitalink.demo / caregiver3@vitalink.demo |

---

## 5. الاختبارات

```powershell
# الواجهة الخلفية: وحدة + تكامل
dotnet test

# الواجهة الأمامية
cd frontend
npm test          # Vitest
npm run lint
npm run build

# خدمة الـ AI
cd ai-service
python -m pytest -q
```

اختبارات التكامل تحتاج SQL Server وتُتخطّى تلقائياً لو غير متاح (تُطبع كـ Skipped وليست Failed).

---

## 6. استكشاف الأخطاء

| المشكلة | الحل |
|---|---|
| `Jwt:Key missing` | نفّذ `dotnet user-secrets set "Jwt:Key" ...` داخل مجلد `src\Vitalink.Api` |
| فشل الاتصال بقاعدة البيانات | تحقق من اسم المثيل في `ConnectionStrings:VitalinkDb` ومن تشغيل خدمة SQL Server |
| الواجهة تعطي 401 على كل الطلبات | الـ API يعمل على منفذ مختلف؛ راجع `frontend/vite.config.ts` |
| لا توجد تنبيهات عند سيناريو حرج | تأكد أن `AlertPolicy:Mode = AiPrimary` وأن خدمة الـ AI تعمل، أو انتظر 60 ثانية ليأتي مسار الاحتياطي |
| المحاكي يرجع 401 | مفتاح `--key` لا يطابق `Ingestion:ApiKey` |
| شهادة HTTPS غير موثوقة | `dotnet dev-certs https --trust` |

---

## English (condensed)

**VITALINK** is a remote patient-monitoring prototype: devices post readings to an ASP.NET Core 9 API, the API normalizes them (units, ranges, idempotency), the AI service scores them and the alert engine opens alerts that doctors and caregivers see in an Arabic RTL React app.

**Stack:** .NET 9 · EF Core 9 · SQL Server 2022 · React 18 + TypeScript + Vite + Tailwind · FastAPI (AI) · xUnit + Vitest + pytest.

**Run it:**
1. `dotnet restore && dotnet build`
2. Set user-secrets in `src/Vitalink.Api`: `Jwt:Key`, `ConnectionStrings:VitalinkDb`, `Seed:DemoPassword`, `Ingestion:ApiKey`, `Ai:ApiKey`.
3. `dotnet ef database update --project src/Vitalink.Infrastructure --startup-project src/Vitalink.Api`
4. `dotnet run --project src/Vitalink.Api -- seed`
5. `dotnet run --project src/Vitalink.Api` (https://localhost:7254)
6. `cd frontend && npm install && npm run dev` (http://localhost:5173)
7. Optional AI service (it calls the backend, not the other way round): `cd ai-service && pip install -r requirements.txt && uvicorn app.main:create_app --factory --port 8000 --env-file .env`
8. Simulator: `dotnet run --project tools/Vitalink.Simulator -- --api https://localhost:7254 --key <key> --scenario critical-spike`

**Demo accounts:** `doctor1@vitalink.demo`, `patient1@vitalink.demo`, `caregiver1@vitalink.demo` (+ more in `SeedDemoData`). Password = `Seed:DemoPassword`.

**Tests:** `dotnet test` (unit + SQL Server integration, integration auto-skips without a server), `npm test`, `python -m pytest -q`.

**Known limitations and demo/defense material:** `docs/KNOWN_LIMITATIONS.md`, `docs/DEMO_SCRIPT.md`, `docs/DEFENSE_GUIDE.md`, `docs/ARCHITECTURE.md`, `docs/API.md`, `docs/SECURITY_CHECKLIST.md`.

All patient data is synthetic. Thresholds are placeholders marked `UNREVIEWED_DEMO`. This is not a medical device and makes no clinical claims.
