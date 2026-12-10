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
