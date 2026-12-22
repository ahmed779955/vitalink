# قائمة مراجعة الأمان (Security Review Checklist)

كل بند مذكور هنا تم فحصه فعلياً في الكود أو بأمر تشغيل، والنتيجة مكتوبة كما ظهرت.

| # | البند | الحالة | الدليل / الملاحظة |
|---|---|---|---|
| 1 | لا أسرار في git | ✅ | `git grep` على أنماط `password=`, `secret=`, `api_key=`, مفاتيح خاصة: لا نتائج خارج بيانات اختبار وهمية (`Demo1234` داخل مشروع الاختبار). كل الأسرار عبر user-secrets. |
| 2 | `.env` وملفات الإعداد المحلي غير متتبَّعة | ✅ | `.gitignore` يستثني `.env`, `.env.*`, `appsettings.Development.Local.json`, `*.user`. |
| 3 | مفتاح JWT من user-secrets وليس من الملف | ✅ | `Program.cs` يرمي استثناءً واضحاً لو `Jwt:Key` غير موجود. |
| 4 | كلمات المرور مُعمّاة (hashed) | ✅ | ASP.NET Core Identity (PBKDF2) — لا تُخزَّن كلمة مرور نصية في أي جدول. |
| 5 | سياسة كلمة مرور | ✅ | 8 أحرف على الأقل، حرف كبير وصغير ورقم مطلوب (`DependencyInjection.AddVitalinkIdentity`). |
| 6 | الحماية من التخمين | ✅ | قفل الحساب 15 دقيقة بعد 5 محاولات فاشلة + Rate limit على `/api/auth/login`: 10 طلبات/دقيقة لكل IP (`AddRateLimiter`). |
| 7 | تفويض على كل نقطة نهاية | ✅ | `[Authorize]` على كل الـ Controllers ما عدا: `auth/login`, `health`, `measurements` و`devices/commands/ack` و`ai/assessments` (محمية بمفتاح API). |
| 8 | تفويض على مستوى المريض (Object-level) | ✅ | `PatientAccessService` يُستدعى في كل قراءة/كتابة تخص مريضاً؛ مغطّى باختبارات وصول (طبيب غير مرتبط → `ACCESS_DENIED`). |
| 9 | فصل صلاحيات الأدوار | ✅ | Doctor / Patient / Caregiver؛ مقدّم الرعاية ممنوع من التاريخ الطبي الكامل (اختبار صريح). |
| 10 | التحقق من ملكية الجهاز عند الإدخال | ✅ | `POST /api/measurements` يرفض جهازاً غير مسجَّل أو غير مرتبط بمريض (`DEVICE_NOT_FOUND` / `DEVICE_NOT_LINKED`). |
| 11 | المصادقة الآلية (أجهزة / AI) | ✅ | `ApiKeyGuard` يقرأ `X-Api-Key` ويقارن بزمن ثابت (`CryptographicOperations.FixedTimeEquals`)، ويفشل مغلقاً لو المفتاح غير مضبوط. |
| 12 | CORS مقيّد | ✅ | أصول محددة من `Cors:AllowedOrigins` (افتراضي `http://localhost:5173`) وليس `*`. |
| 13 | HTTPS | ✅ | `app.UseHttpsRedirection()`. شهادة التطوير تُثق بها عبر `dotnet dev-certs https --trust`. |
| 14 | عدم تسريب تفاصيل داخلية في الأخطاء | ✅ | `ProblemDetailsMiddleware` يُرجع `{status, code, title}` فقط؛ الاستثناءات غير المتوقعة تصبح `INTERNAL_ERROR` بدون stack trace للمستخدم. |
| 15 | SQL Injection | ✅ | كل الاستعلامات عبر EF Core مع Parameters؛ لا SQL نصي مبني من مدخلات المستخدم. |
| 16 | XSS في الواجهة | ✅ | لا `dangerouslySetInnerHTML` في المشروع (`grep` نظيف)؛ React يهرّب النصوص افتراضياً. |
| 17 | التحقق من المدخلات (Backend) | ✅ | FluentValidation على كل أوامر الكتابة + تحقق نطاق القراءات (`VALUE_OUT_OF_SENSOR_RANGE`) وتحويل وحدات صريح (`UNIT_NOT_SUPPORTED`). |
| 18 | التحقق من المدخلات (Frontend) | ✅ | zod schema على كل النماذج (تسجيل الدخول، إضافة مريض، تغيير كلمة المرور). |
| 19 | Idempotency ومنع التكرار | ✅ | `eventId` فريد على مستوى قاعدة البيانات؛ نفس المحتوى → 200 duplicate، محتوى مختلف → 409. |
| 20 | حزم بلا ثغرات معروفة (NuGet) | ✅ | `dotnet list package --vulnerable --include-transitive` → لا نتائج في أي مشروع. |
| 21 | حزم بلا ثغرات معروفة (npm) | ✅ | `npm audit --omit=dev` → **0 vulnerabilities** بعد ترقية react-router 7 / zod 4 / i18next 26. |
| 22 | حزم Python | ⚠️ | `pip` بدون `--require-hashes`؛ الاعتماديات مثبّتة بإصدارات في `requirements.txt`. لا أداة `pip-audit` متاحة في بيئة البناء — يُنصح بتشغيلها على جهازك: `pip install pip-audit && pip-audit`. |
| 23 | بيانات وهمية فقط | ✅ | كل الأشخاص والبريد على نطاق `vitalink.demo` ومولّدة صناعياً. |
| 24 | السجلات لا تحتوي بيانات شخصية | ✅ | السجلات تسجّل معرّفات (`MeasurementId`, `DeviceId`) لا أسماء أو قيماً حيوية. |
| 25 | الجلسة وتخزين التوكن | ⚠️ | التوكن في `sessionStorage` + الذاكرة (بديل مقبول لنموذج تجريبي بدون refresh token). المخاطرة: XSS. لو أردت تحسيناً: httpOnly cookie + refresh token. موثّقة في `KNOWN_LIMITATIONS.md`. |
| 26 | انتهاء صلاحية التوكن | ✅ | 60 دقيقة (`Jwt:ExpiryMinutes`)؛ لا يوجد refresh token (قيد موثّق). |
| 27 | صلاحية الأوامر على الأجهزة | ✅ | `HardwareCommands:ExpirySeconds = 60` و`MaxAttempts = 3`؛ خدمة خلفية تُنهي الأوامر المنتهية. |
| 28 | موافقة المريض قبل مقدّم الرعاية | ✅ | الربط يبدأ `Pending`، والوصول لا يُمنح إلا بعد `consent`؛ `revoke` يلغي الوصول فوراً. |

## كيف تعيد الفحص بنفسك

```powershell
# أسرار
git grep -nEi "password\s*=\s*\"|secret\s*=\s*\"|api[_-]?key\s*=\s*\"[A-Za-z0-9]{8,}|BEGIN [A-Z ]*PRIVATE KEY"

# حزم .NET
dotnet list package --vulnerable --include-transitive

# حزم الواجهة
cd frontend; npm audit --omit=dev

# XSS
cd frontend; grep -rn "dangerouslySetInnerHTML" src
```
