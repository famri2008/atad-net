# عتاد | ATAD — نسخة ASP.NET Core

نسخة عرض غير رسمية ببيانات تجريبية، وليس لها اعتماد أمني. تعيد هذه النسخة بناء النواة التشغيلية لعتاد (المخازن والذخيرة والصلاحية والمعايرة وطلبات التموين) كتطبيق ASP.NET Core على .NET 10 بطبقات منفصلة، وتتكامل مع ASP.NET Core Identity وEF Core.

- تفاصيل البنية وخريطة الوحدات القديمة وضوابط الأمن في `ARCHITECTURE.md`.

## المتطلبات

| الغرض | المطلوب |
|---|---|
| البناء والتطوير | .NET SDK 10.0 (اختُبر على 10.0.404) |
| تشغيل الحزمة المحمولة | لا شيء؛ الحزمة self-contained وتعمل دون تثبيت .NET |
| قاعدة البيانات | SQLite مضمنة افتراضياً، أو SQL Server 2019 فأحدث اختيارياً |

## التشغيل السريع من المصدر (تطوير)

```bash
dotnet tool restore                     # يثبت dotnet-ef المحلي
dotnet build Atad.sln
dotnet test                             # 44 اختباراً
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Atad.Web
```

بيئة Development تحمّل البيانات التجريبية. افتح `http://127.0.0.1:5080`. كلمات المرور الأولية تُكتب مرة واحدة في `src/Atad.Web/data/initial-credentials.txt`؛ احذف الملف بعد أول دخول.

### الحسابات التجريبية

الحسابات معرّفة برموز ورتب، دون أسماء أشخاص.

| الرمز | الدور | الرتبة / المنصب |
|---|---|---|
| `admin` | مدير النظام (يغيّر كلمة المرور إلزامياً عند أول دخول) | — |
| `commander` | قائد | عميد / قائد الإمداد والتموين |
| `depot.officer` | ضابط تموين | رائد / المستودع المركزي |
| `depot.inspector` | ضابط تموين | ملازم أول / فحص واستلام |
| `asp.keeper` | أمين مستودع | رقيب / مستودع الذخيرة |
| `bn11.officer` | ضابط تموين | نقيب / الكتيبة 11 |
| `bn11.keeper` | أمين مستودع | رقيب أول / الكتيبة 11 |
| `co111.keeper` | أمين مستودع | عريف / السرية 111 |
| `cataloger`، `viewer` | مفهرس / مطّلع | — |

## الحزمة المحمولة (ذاكرة خارجية)

1. فك الضغط في أي مجلد أو على ذاكرة USB.
2. شغّل الحزمة:
   - Windows: `run.bat --demo` مع البيانات التجريبية، أو `run.bat` لتثبيت نظيف.
   - Linux: `./run.sh --demo` أو `./run.sh`.
3. في Windows يفتح المتصفح تلقائياً، وفي Linux افتح `http://127.0.0.1:5080`. كلمات المرور في `data\initial-credentials.txt`.
4. كل البيانات (القاعدة والمرفقات والمفاتيح والسجلات والنسخ) في مجلد `data` بجانب البرنامج. لنقل النظام إلى جهاز آخر انقل المجلد كاملاً.

في الوضع المحمول يرفض التطبيق الاستماع إلا على 127.0.0.1، لأنه يعمل بـ HTTP دون تشفير. للتشغيل على شبكة استخدم وضع الخادم أدناه.

## أوامر التشغيل والصيانة (بدل ملفات .bat القديمة)

| الأمر | الوظيفة |
|---|---|
| `Atad.Web migrate` أو `scripts/migrate.(sh/bat)` | تطبيق ترحيلات EF أو تهيئة قاعدة فارغة (آمن للتكرار) |
| `Atad.Web backup [--out <مجلد>]` أو `scripts/backup.(sh/bat)` | نسخة احتياطية مباشرة (القاعدة والمرفقات وبيان SHA-256) |
| `Atad.Web restore <ملف.zip>` أو `scripts/restore.(sh/bat)` | استعادة بعد التحقق، مع نسخة تلقائية قبل الاستعادة. أوقف التطبيق أولاً |
| `Atad.Web create-admin <user>` أو `scripts/create-admin.(sh/bat)` | إنشاء مدير إضافي؛ كلمة المرور من `ATAD_NEW_ADMIN_PASSWORD` أو تُطبع مرة واحدة |

من المصدر استخدم `dotnet run --project src/Atad.Web -- <الأمر>`. يوفّر التطبيق أيضاً صفحة **النسخ الاحتياطي** للمدير، وفحص الصحة على `/health`.

## الإعداد والأسرار

ترتيب مصادر الإعداد: `appsettings.json` ثم `appsettings.{Environment}.json` ثم User Secrets (في Development) ثم متغيرات البيئة ذات البادئة `ATAD_` ثم وسائط سطر الأوامر. الشرطتان السفليتان `__` تعنيان مستوى متداخلاً. لا توضع أي أسرار في الملفات.

| المتغير | المعنى |
|---|---|
| `ATAD_Storage__Provider` | `Sqlite` (افتراضي) أو `SqlServer` |
| `ATAD_Storage__DataDirectory` | مجلد البيانات (افتراضي `data` بجانب البرنامج) |
| `ATAD_ConnectionStrings__Atad` | سلسلة اتصال SQL Server (لا تُستخدم مع SQLite) |
| `ATAD_Security__RequireHttps` | `true` في الإنتاج: HTTPS وHSTS وملفات تعريف ارتباط Secure |
| `ATAD_Security__TrustedProxies__0` | عنوان الوكيل العكسي الموثوق (nginx) |
| `ATAD_Security__LoginAttemptsPerMinute` | حد محاولات الدخول لكل عنوان IP (افتراضي 10) |
| `ATAD_Kestrel__Certificates__Default__Path` / `__Password` | شهادة TLS عند تشغيل Kestrel مباشرة |
| `ATAD_Seed__AdminPassword` | كلمة مرور المدير الأولى، وإلا تُولَّد عشوائياً |
| `ATAD_Seed__DemoData` / `ATAD_Seed__DemoPassword` | تحميل البيانات التجريبية وكلمة مرورها |
| `ATAD_NEW_ADMIN_PASSWORD` | كلمة مرور الأمر `create-admin` |

User Secrets للتطوير:

```bash
dotnet user-secrets --project src/Atad.Web set "Seed:AdminPassword" "Adm!n-Dev-2026-xyz"
dotnet user-secrets --project src/Atad.Web set "ConnectionStrings:Atad" "Server=localhost;Database=Atad;Trusted_Connection=True;TrustServerCertificate=True"
```

## قاعدة البيانات والترحيلات

- الترحيلات موجودة لكل مزوّد في `src/Atad.DataAccess/Migrations/Sqlite` و`Migrations/SqlServer`، وتُطبَّق تلقائياً عند التشغيل أو بالأمر `migrate`.
- جدول التدقيق للإضافة فقط، بمشغّلات (triggers) تمنع التعديل والحذف على مستوى القاعدة.
- لإضافة ترحيل جديد بعد تعديل النموذج:

```bash
dotnet ef migrations add <Name> --project src/Atad.DataAccess --startup-project src/Atad.Web --context SqliteAtadDbContext   -o Migrations/Sqlite
dotnet ef migrations add <Name> --project src/Atad.DataAccess --startup-project src/Atad.Web --context SqlServerAtadDbContext -o Migrations/SqlServer
```

- لإنشاء سكربت SQL للمراجعة قبل التطبيق على الخادم:

```bash
dotnet ef migrations script --idempotent --project src/Atad.DataAccess --startup-project src/Atad.Web --context SqlServerAtadDbContext -o atad.sql
```

## النشر على خادم (Linux)

1. انشر حزمة self-contained:

   ```bash
   dotnet publish src/Atad.Web -c Release -r linux-x64 --self-contained -o /opt/atad
   ```

2. انسخ `deploy/atad.env.sample` إلى `/etc/atad/atad.env` واملأ القيم، ثم اضبط صلاحية الملف على 640.
3. ثبّت الخدمة: انسخ `deploy/atad.service` إلى `/etc/systemd/system/`، ثم نفّذ `systemctl enable --now atad`.
4. فعّل الوكيل العكسي `deploy/nginx-atad.conf` مع شهادة TLS.
5. تحقق بالأمر `curl -s https://atad.example.local/health`.

مع SQL Server تؤخذ النسخ الاحتياطية للقاعدة بأدوات SQL Server الأصلية. تبقى المرفقات في `DataDirectory/attachments` ويجب تضمينها في نسخ نظام الملفات.

## التحقق بعد التشغيل

- `GET /health` يعيد `{"status":"Healthy"}`.
- الصفحات دون دخول تُحوَّل إلى صفحة الدخول.
- الترويسات `Content-Security-Policy` و`X-Frame-Options: DENY` و`nosniff` و`Referrer-Policy` موجودة: `curl -I http://127.0.0.1:5080/Account/Login`.
- `dotnet test` يمر بالكامل (44 اختباراً). تغطي الاختبارات:
  - قواعد الصلاحية والمعايرة ورموز المستندات.
  - الترويسات والتحويل والقفل بعد 5 محاولات والرفض المسجَّل.
  - إلزامية تغيير كلمة مرور المدير، وحماية جدول التدقيق.
  - رقم الدفعة الإلزامي ومنع صرف غير الصالح.
  - الأقرب انتهاءً أولاً (FEFO) مع سبب التجاوز، وفصل المهام.

## حدود معروفة

- هذه النسخة نواة تشغيلية وليست كل شاشات النسخة 6.7. الوحدات غير المنقولة مذكورة في `ARCHITECTURE.md` (منها الجرد بثلاثة فرق، والمكتبة، واللجان، والحزم، واستيراد Excel).
- اختُبرت على Linux فقط. حزمة Windows مبنية لكنها لم تُشغَّل فعلياً على جهاز Windows.
- SQLite مناسبة لعشرات المستخدمين المتزامنين. للتشكيل الواسع استخدم SQL Server، وقد بُنيت ترحيلاته لكنها لم تُختبر على خادم SQL Server فعلي في هذه البيئة.
- العتبات (أيام التنبيه وحدود التمديد) قيم افتراضية قابلة للضبط في `Atad` داخل `appsettings.json`، وتحتاج اعتماد الجهة المختصة.

---

## English summary

ATAD .NET is an N-Tier ASP.NET Core (.NET 10) refactor of the ATAD demo (warehouses, ammunition, shelf life, calibration, requisitions). It is a demo build: non-official, with demo data and no security accreditation.

- Build and test: `dotnet tool restore && dotnet build && dotnet test`.
- Run in development: `ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Atad.Web`, then open http://127.0.0.1:5080. Initial passwords are in `src/Atad.Web/data/initial-credentials.txt`.
- Portable package: `run.bat --demo` or `./run.sh --demo`. It binds to loopback only.
- Production:
  - Set `Security:RequireHttps=true`.
  - Use SQL Server through `ATAD_Storage__Provider` and `ATAD_ConnectionStrings__Atad`.
  - Supply secrets through environment variables only.
  - See `deploy/`.
- Operations: `Atad.Web migrate | backup [--out DIR] | restore FILE | create-admin USER`, plus `/health`.
- See `ARCHITECTURE.md` for the module-to-layer map and the security controls.
