# معمارية النظام (Architecture)

## 1. نظرة عامة

```mermaid
flowchart LR
    subgraph Devices["الأجهزة / المحاكي"]
        SIM["Vitalink.Simulator<br/>(7 سيناريوهات)"]
        ESP["ESP32 + مستشعرات<br/>(مستقبلاً، Phase 10)"]
    end

    subgraph AI["خدمة الذكاء الاصطناعي (FastAPI)"]
        ING["POST /ingest"]
        MODEL["Model adapter<br/>stat-baseline / sklearn / python_module"]
        OUT["Outbox + retry"]
    end

    subgraph Backend["ASP.NET Core 9 API"]
        MW["JWT + ProblemDetails<br/>+ ApiKeyGuard"]
        MEAS["Measurements<br/>(Ingestion)"]
        ASSESS["AI assessments"]
        RULES["Rule assessor<br/>(UNREVIEWED_DEMO)"]
        ENGINE["Alert engine"]
        BG["Background services<br/>connectivity / command expiry /<br/>AI-silence fallback"]
    end

    DB[("SQL Server 2022<br/>15 جدول — ERD v2")]
    WEB["React + TypeScript<br/>عربي RTL"]

    SIM -->|"POST /api/measurements<br/>X-Api-Key"| MEAS
    SIM -->|"POST /ingest"| ING
    ING --> MODEL --> OUT -->|"POST /api/ai/assessments<br/>X-Api-Key"| ASSESS
    ESP -.->|"MQTT (لم يُنفّذ)"| ING

    MEAS --> DB
    ASSESS --> DB
    ASSESS --> ENGINE
    RULES --> ENGINE
    ENGINE --> DB
    BG --> DB

    WEB -->|"REST /api"| MW
    MW --> MEAS
    MW --> DB
```

**قاعدة التصميم الأساسية:** الواجهة الخلفية هي المالك الوحيد للتنبيهات. خدمة الـ AI تُصدر تقييماً (assessment) فقط، والـ Backend يقرر إن كان يفتح تنبيهاً أم لا.

## 2. الطبقات (Layers)

```mermaid
flowchart TD
    API["Vitalink.Api<br/>Controllers · Middleware · Security · Program.cs"]
    APP["Vitalink.Application<br/>Services · DTOs · Validators · ServiceException"]
    INF["Vitalink.Infrastructure<br/>EF Core · DbContext · Configurations · Services · Migrations"]
    DOM["Vitalink.Domain<br/>Entities · Enums (لا يعتمد على أي طبقة)"]

    API --> APP
    API --> INF
    INF --> APP
    APP --> DOM
    INF --> DOM
```

- **Domain**: كيانات ERD v2 فقط، بدون EF أو ASP.NET.
- **Application**: منطق الاستخدام + عقود الخدمات + الأخطاء (`ServiceException` بكود خطأ ثابت).
- **Infrastructure**: EF Core، التهيئة (Configurations)، الهجرات، وخدمات التنفيذ (Ingestion, AlertStore, AlertQueryService, AiAssessmentService, DeviceService, HardwareCommandService, DashboardService, SeedService, PatientAccessService).
- **Api**: Controllers رقيقة، JWT، `ProblemDetailsMiddleware`، `ApiKeyGuard`، وخدمات الخلفية.

## 3. مسار القراءة إلى التنبيه (Sequence)

```mermaid
sequenceDiagram
    autonumber
    participant S as Simulator
    participant A as AI Service
    participant API as Backend API
    participant DB as SQL Server
    participant E as Alert Engine
    participant W as Web App

    S->>A: POST /ingest (eventId, device, readings)
    A->>A: تحقق من الوحدات + نافذة القراءات + الموديل
    A->>API: POST /api/ai/assessments (X-Api-Key)
    API->>DB: idempotency (eventId) + تخزين Measurement + MeasurementValues
    alt eventId مكرر بنفس المحتوى
        API-->>A: 200 duplicate (بدون تكرار)
    else eventId مكرر بمحتوى مختلف
        API-->>A: 409 DUPLICATE_EVENT_PAYLOAD_MISMATCH
    end
    API->>DB: RiskAssessment (score, severity, modelVersion)
    API->>E: تقييم القرار (AlertPolicy)
    E->>DB: Alerts + AlertRecipients (لو انطبقت الشروط)
    W->>API: GET /api/alerts?status=Open
    API-->>W: التنبيهات + حالة كل مستلم
    W->>API: POST /api/alerts/{id}/acknowledge
    API->>DB: AlertRecipients.AcknowledgedAt
```

### قرار فتح التنبيه (AlertPolicy)

| الإعداد | القيمة الافتراضية | المعنى |
|---|---|---|
| `Mode` | `AiPrimary` | الـ AI هو المشغّل الأساسي للتنبيه |
| `ConsecutiveCriticalToOpen` | 1 | قراءة حرجة واحدة تكفي |
| `ConsecutiveWarningToOpen` | 2 | قراءتان متتاليتان للتحذير |
| `AutoCloseAfterNormalReadings` | 5 | إغلاق تلقائي بعد 5 قراءات طبيعية |
| `CooldownMinutes` | 5 | منع تكرار التنبيه لنفس السبب |
| `AiSilenceFallbackSeconds` | 60 | لو صمت الـ AI، تعمل القواعد كمسار احتياطي |

في وضع `AiPrimary`: قراءة القواعد وحدها **لا تفتح تنبيهاً** (مغطّى باختبار وحدة صريح). وضع `RulesOnly` موجود للاختبار والمقارنة.

## 4. نموذج الأمان

```mermaid
flowchart LR
    U["مستخدم"] -->|"POST /api/auth/login"| T["JWT (60 دقيقة)"]
    T -->|"Authorization: Bearer"| P["سياسات الأدوار<br/>Doctor / Patient / Caregiver"]
    P --> ACC["PatientAccessService<br/>هل هذا المستخدم مسموح له بهذا المريض؟"]
    DEV["جهاز / محاكي"] -->|"X-Api-Key"| K["ApiKeyGuard<br/>(مقارنة بزمن ثابت، fail-closed)"]
    AIS["خدمة AI"] -->|"X-Api-Key"| K
```

- كل نقطة نهاية للمرضى تمر عبر `PatientAccessService` (طبيب مرتبط، مريض نفسه، أو مقدّم رعاية موافَق عليه).
- مقدّم الرعاية لا يرى التاريخ الطبي الكامل — فقط القراءات الحالية والتنبيهات (مفروض في الخدمة، ومغطّى باختبارات).
- الأخطاء تُرجع `ProblemDetails` بكود ثابت (`NOT_FOUND`, `ACCESS_DENIED`, ...) بدون تسريب تفاصيل داخلية.

## 5. النشر أثناء العرض

```mermaid
flowchart LR
    B1["متصفح"] --> F["Vite dev server :5173"]
    F -->|"proxy /api"| API["Kestrel :7254"]
    API --> SQL[("SQL Server 2022")]
    SIM["Simulator"] --> API
    SIM -.->|"اختياري"| AIS["FastAPI :8000"]
    AIS --> API
```

كل الخدمات على جهاز واحد أثناء العرض. لا Docker ولا نشر سحابي — خارج نطاق المشروع.
