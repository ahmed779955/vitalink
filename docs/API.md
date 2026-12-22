# ملخص الـ API

- العنوان الأساسي: `https://localhost:7254` (أو `http://localhost:5039`)
- المصادقة: `Authorization: Bearer <JWT>` لكل النقاط ما عدا المعلَّمة بـ Anonymous أو API key.
- الأخطاء: `application/problem+json` مع `code` ثابت (مثال: `ACCESS_DENIED`, `VALIDATION_FAILED`, `DUPLICATE_EVENT_PAYLOAD_MISMATCH`).
- Swagger: `/swagger` في بيئة Development.

## Auth — `api/auth`
| Method | Route | الوصف |
|---|---|---|
| POST | `/login` | Anonymous — يرجع `{accessToken, expiresAt, user{id,email,name,role}}` |
| GET | `/me` | بيانات المستخدم الحالي |
| POST | `/change-password` | تغيير كلمة المرور (يتحقق من الحالية وسياسة كلمة المرور) |

## Patients — `api/patients`
| Method | Route | الوصف |
|---|---|---|
| GET | `` | قائمة المرضى (طبيب: مرضاه، مقدّم رعاية: مرضاه، مريض: نفسه) + بحث + ترقيم + فلتر خطورة |
| GET | `{id}` | تفاصيل مريض حسب الصلاحية |
| POST | `` | إنشاء مريض + حساب + كلمة مرور مؤقتة (Doctor) |
| PUT | `{id}` | تعديل البيانات الأساسية |
| PATCH | `{id}/status` | تفعيل / تعطيل |
| GET/POST/PUT/DELETE | `{id}/emergency-contacts[/{contactId}]` | جهات الاتصال في الطوارئ |
| GET | `{id}/care-team` | الفريق المعالج + مقدّمو الرعاية وحالة الموافقة |
| POST/DELETE | `{id}/doctors[/{assignmentId}]` | ربط / فك طبيب |
| POST | `{id}/caregivers` | ربط مقدّم رعاية (يبقى Pending حتى موافقة المريض) |

## Measurements
| Method | Route | الوصف |
|---|---|---|
| GET | `/api/measurement-types` | أنواع القراءات ووحداتها |
| POST | `/api/measurements` | API key — إدخال قراءة من جهاز (idempotent بـ `eventId`) |
| GET | `/api/patients/{id}/measurements` | قراءات مريض (فلتر نوع/وقت + ترقيم) |
| GET | `/api/patients/{id}/measurements/latest` | أحدث قراءة لكل نوع + قِدَم القراءة |
| GET | `/api/patients/{id}/series` | سلاسل زمنية للرسوم (1h/6h/24h/7d) |

## Alerts — `api/alerts`
| Method | Route | الوصف |
|---|---|---|
| GET | `` | قائمة التنبيهات (فلتر status/severity/patient) |
| GET | `unread-count` | عدّاد الجرس |
| GET | `{id}` | تفاصيل + المستلمون وحالة القراءة والإقرار + نتيجة الأمر على الجهاز |
| POST | `{id}/read` | تعليم كمقروء |
| POST | `{id}/acknowledge` | إقرار الاستلام |
| POST | `{id}/resolve` | إغلاق التنبيه (Doctor) |

## Devices — `api/devices`
| Method | Route | الوصف |
|---|---|---|
| GET | `` | الأجهزة + حالة الاتصال + المريض المرتبط |
| POST | `` | تسجيل جهاز |
| PATCH | `{id}` | تعديل (اسم، تفعيل) |
| PATCH | `{id}/assignment` | ربط / فك جهاز بمريض |
| GET | `{id}/commands` | أوامر الجهاز وحالة الإرسال والإقرار |

## Hardware commands — `api/devices/commands`
| Method | Route | الوصف |
|---|---|---|
| POST | `{commandId}/ack` | API key — الجهاز يؤكد تنفيذ الأمر |

## AI — `api/ai`
| Method | Route | الوصف |
|---|---|---|
| POST | `assessments` | API key (`Ai:ApiKey`) — تستدعيه خدمة الـ AI؛ يخزّن التقييم ويشغّل محرك التنبيهات |

## Config — `api/config/risk-rules`
| Method | Route | الوصف |
|---|---|---|
| GET | `/api/config/risk-rules` (و alias `/api/risk-rules`) | قواعد الخطورة الحالية + `reviewStatus: UNREVIEWED_DEMO` |

## Dashboard — `api/dashboard`
| Method | Route | الوصف |
|---|---|---|
| GET | `summary` | عدد المرضى، تنبيهات حرجة/تحذير، أجهزة متصلة، توزيع الخطورة، أحدث التنبيهات |

## Caregiver links — `api/caregiver-links`
| Method | Route | الوصف |
|---|---|---|
| POST | `{assignmentId}/consent` | موافقة المريض على مقدّم الرعاية |
| POST | `{assignmentId}/revoke` | إلغاء الربط |

## Doctors — `api/doctors`
| Method | Route | الوصف |
|---|---|---|
| GET | `` | قائمة الأطباء (لاختيار طبيب في ربط الفريق) |

## Health
| Method | Route | الوصف |
|---|---|---|
| GET | `/api/health` | Anonymous — liveness |
| GET | `/api/health/ready` | فحص الاتصال بقاعدة البيانات |
