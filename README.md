# Nexus — نيكسس

تطبيق ويندوز أصلي (مش HTML) لإدارة شركة افتراضية تدير الشركة الحقيقية: مبنى لوفت تفاعلي بإدارات ووكلاء AI، كانبان مهام بتنفيذ فعلي، موافقات بشرية قبل أي صرف/إرسال/نشر، تقرير صباحي وروتينات مجدولة، ومزوّدون متعددون.

## التثبيت (الطريقة المفضلة)
نزّل `NexusSetup.exe` من أحدث Release وشغّله: هيتثبّت في `%LocalAppData%\Nexus` مع اختصار سطح مكتب وقائمة ابدأ وإلغاء تثبيت من إعدادات الويندوز، وخيار تشغيل مع الويندوز. لو اختصار ما اتعملش (مثلًا سطح مكتب OneDrive أو محمي) التثبيت بيكمل عادي وبيظهر تنبيه عربي، والبرنامج يشتغل من مجلد التثبيت. أول تشغيل هيظهر معالج إعداد: اسم الشركة، اكتشاف Codex/Claude Code على جهازك أو مفتاح API، واختيار الإدارات.

## النسخة المحمولة
نزّل `VirtualCompanyHQ.exe` وشغّله مباشرة بدون تثبيت. البيانات في مجلد `VirtualCompanyData` جنب ملف البرنامج في الحالتين.

## المزوّدون وMCP
- Groq وGemini وOpenAI وClaude API بمفاتيح مشفّرة DPAPI على جهازك، وCodex CLI وClaude Code CLI من حساباتك المحلية.
- عميل MCP: ضيف سيرفرات أدوات (stdio) والوكيل يستخدمها في حلقة تنفيذ.
- خادم MCP: نفس الملف بـ `--mcp-server` يعرض list_departments, list_tasks, add_task, list_approvals, request_approval, morning_report لأي عميل MCP.
- Muse الشخصي مفيش له API/MCP endpoint للربط كمزوّد داخل التطبيق.

## التحديث التلقائي
التطبيق يتحقق عند كل تشغيل من أحدث GitHub Release ويعرض تنزيل النسخة الأحدث وتثبيتها وإعادة التشغيل.

## إصدار نسخة جديدة
1. عدّل `AppVersion` في `native/Program.cs`.
2. ابني التطبيق: `dotnet publish native -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true`
3. انسخ الـ exe الناتج إلى `installer/payload.exe` وابنِ المثبّت بنفس الأوامر على `installer/NexusSetup.csproj`.
4. انشر Release فيه `VirtualCompanyHQ.exe` و`NexusSetup.exe`.
