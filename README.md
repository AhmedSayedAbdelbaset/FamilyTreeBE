# FamilyTreeBE

Backend لموقع شجرة العائلة. مبني بـ .NET 8 Web API، و EF Core، و SQL Server.

## المرحلة الأولى
- الشجرة بتمشي على خط الأب بس (ذكور). كل شخص ليه أب واحد، ما عدا أول الشجرة.
- ينفع يبقى فيه أكتر من عيلة. العيلة بتتعرف باسمها ومكانها مع بعض، عشان عيلتين ممكن يبقى ليهم نفس الاسم.
- الدخول من غير باسورد: الشخص بيكتب اسمه رباعي واسم عيلته (`POST /api/identify`).
- الأسماء بتتقارن بعد توحيد الكتابة، فـ "عبد الباسط" زي "عبدالباسط"، و "أحمد" زي "احمد"، و "ة" زي "ه"، و "ى" زي "ي".

## الهيكل
| المشروع | المحتوى |
|---|---|
| `src/FamilyTree.Domain` | الكيانات `Family` و `Person`، و `NameNormalizer` |
| `src/FamilyTree.Application` | الخدمات والـ DTOs ومنطق البحث بالاسم الرباعي |
| `src/FamilyTree.Infrastructure` | `DbContext` والـ migrations |
| `src/FamilyTree.Api` | الـ controllers ومعالجة الأخطاء والـ CORS |
| `tests/FamilyTree.Tests` | اختبارات xUnit على SQLite in-memory |

## التشغيل
محتاج .NET 8 SDK و SQL Server LocalDB.

```powershell
dotnet run --project src/FamilyTree.Api --launch-profile http
```

- الـ API بيشتغل على `http://localhost:5175`، والـ Swagger على `http://localhost:5175/swagger`.
- في الـ Development، الـ migrations بتتطبق لوحدها أول ما الـ API يشتغل.
- الـ connection string موجود في `appsettings.json` تحت `ConnectionStrings:FamilyTree`.

```powershell
dotnet test
```

## الـ API
| Method | Path | الوظيفة |
|---|---|---|
| POST | `/api/identify` | يدوّر على الشخص باسمه الرباعي جوه العيلة |
| GET | `/api/families?name=` | البحث عن عيلة بالاسم |
| POST | `/api/families` | إضافة عيلة بسلسلة الأسماء، من الجد الأكبر لحد الشخص |
| GET | `/api/families/{id}/tree` | كل أفراد العيلة في list واحدة |
| POST | `/api/families/{id}/root-father` | إضافة أب فوق أول الشجرة |
| POST | `/api/persons` | إضافة ابن |
| POST | `/api/persons/{id}/lineage` | إضافة سلسلة أبناء تحت شخص |
| PUT | `/api/persons/{id}` | تعديل شخص |
| DELETE | `/api/persons/{id}` | حذف شخص (لازم ميكونش ليه أولاد) |

## Migration جديد
```powershell
dotnet ef migrations add <Name> -p src/FamilyTree.Infrastructure -s src/FamilyTree.Api -o Persistence/Migrations
```

## الرفع على الإنترنت (موقع واحد)
الـ API بيعرض تطبيق Angular من `wwwroot`، يعني الموقع كله بيبقى على لينك واحد ومش محتاجين CORS. أي رابط مش تحت `/api` بيرجّع `index.html`، فلينكات زي `/families/{id}` بتفتح عادي.

1. ابني الـ package:
   ```powershell
   ./scripts/publish-site.ps1 -FrontendPath ..\FamilyFE
   ```
   الناتج هيبقى في `publish/site` و `publish/familytree-site.zip`.
2. الـ connection string مش موجود في الملفات خالص. بيتحط في لوحة التحكم بتاعة الاستضافة كـ environment variable اسمه `ConnectionStrings__FamilyTree`.
3. ارفع محتوى الـ package للموقع. أول ما الـ API يشتغل في Production، بيعمل الجداول لوحده، لأن `Database:MigrateOnStartup` قيمته `true`.

### الاستضافة على MonsterASP.NET (مجاني)
1. اعمل حساب على [monsterasp.net](https://www.monsterasp.net/ASP.NET-Freehosting/). مش محتاج كريديت كارد.
2. اعمل موقع على دومين فرعي مجاني، زي `alshani.runasp.net`، واختار .NET 8.
3. اعمل داتابيز MSSQL. بعدين من **Databases ← الداتابيز ← Users ← Connection string** انسخ الـ **Local access**.
4. من **Websites ← الموقع ← Scripting ← Environment variables** ضيف متغير، الـ Name بتاعه `ConnectionStrings__FamilyTree`، والـ Value هو الـ connection string اللي نسخته. دوس **Add**، وبعدها **Restart application**.
5. من **Files** ارفع `familytree-site.zip`، ودوس **Unzip**. خلي الـ Target `/wwwroot`، وعلّم على Overwrite و Restart application pool.
6. لو ظهر error 500، ادخل على **Logs** وافتح الـ Application Error.
7. فعّل HTTPS (Let's Encrypt) من لوحة التحكم.

### الداتا: نقل و backup
```powershell
# نقل عيلة من جهازك للموقع
python scripts/familytree_data.py copy --source http://localhost:5175 --family-id <id> --target https://alshani.runasp.net

# backup لكل العائلات اللي على الموقع (اعمله بانتظام، لأن الموقع من غير حماية في المرحلة دي)
python scripts/familytree_data.py backup --source https://alshani.runasp.net

# رجّع عيلة من ملف backup
python scripts/familytree_data.py copy --from-file backups/<file>.json --family-id <id> --target https://...
```
