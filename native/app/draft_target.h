#pragma once
#include "../core/core.h"
#include "../core/text.h"
#include "../ui/ui.h"
#include <algorithm>
#include <string_view>
#include <utility>

namespace lefty {

// Bind to a specific Lefty draft, never to the foreground application.
struct DraftTarget {
    ui::Page page{ui::Page::History};

    static DraftTarget read(ui::View& view) {
        DraftTarget target;
        target.page=view.page();
        target.edit=view.editor(target.page);
        if (!target.writable(view) || target.edit!=view.editor()) return {};
        target.before=view.text();
        SendMessageW(target.edit,EM_GETSEL,reinterpret_cast<WPARAM>(&target.first),
                     reinterpret_cast<LPARAM>(&target.last));
        if (target.first>target.last || target.last>target.before.size()) return {};
        return target;
    }

    bool insert(ui::View& view,core::Model& model,const std::wstring& text) const {
        const bool quick=page==ui::Page::Quick;
        if (!writable(view) || model.draft(quick)!=before || text.size()>core::Model::noteLimit ||
            before.size()-(last-first)>core::Model::noteLimit-text.size() ||
            core::blank(text) || !core::validText(text)) return false;
        DWORD a{},b{};
        SendMessageW(edit,EM_GETSEL,reinterpret_cast<WPARAM>(&a),reinterpret_cast<LPARAM>(&b));
        if (a!=first || b!=last) return false;
        auto expected=before;
        expected.replace(first,last-first,text);
        if (!core::validText(expected) ||
            expected.size()>static_cast<size_t>(SendMessageW(edit,EM_GETLIMITTEXT,0,0))) return false;

        // Preallocate the verification buffer before modifying the control.
        std::wstring buffer((std::max)(before.size(),expected.size())+1,L'\0');
        auto matches=[&](const std::wstring& value) {
            const int size=GetWindowTextLengthW(edit);
            return static_cast<size_t>(size)==value.size() && GetWindowTextW(edit,buffer.data(),size+1)==size &&
                std::wstring_view(buffer.data(),value.size())==value;
        };
        if (!matches(before)) return false;
        SendMessageW(edit,EM_REPLACESEL,TRUE,reinterpret_cast<LPARAM>(text.c_str()));
        if (!matches(expected)) return false;
        // EN_CHANGE updates only the active draft. Never switch pages or
        // call WM_SETTEXT here: both the caret and undo belong to this edit.
        if (model.draft(quick)!=expected) model.edit(quick,std::move(expected));
        return true;
    }

private:
    HWND edit{};
    DWORD first{},last{};
    std::wstring before;

    bool writable(ui::View& view) const {
        return page!=ui::Page::History && edit && edit==view.editor(page) &&
            GetWindowThreadProcessId(edit,nullptr)==GetCurrentThreadId() && GetParent(edit)==view.window() &&
            IsWindowEnabled(edit) && !(GetWindowLongPtrW(edit,GWL_STYLE)&(ES_READONLY|ES_PASSWORD)) &&
            !SendMessageW(edit,EM_GETPASSWORDCHAR,0,0);
    }
};

// Synthetic inputs on the host's own hidden editors. The normal change
// callback remains installed so an undo must update the model as well.
inline bool testDraftTarget(ui::View& view,core::Model& model) {
    using ui::Page;
    if (view.page()!=Page::Desk || !model.draft(false).empty() || !model.draft(true).empty()) return false;
    const auto desk=view.editor();
    if (!DraftTarget::read(view).insert(view,model,L"A") || view.text()!=L"A" || model.draft(false)!=L"A") return false;
    SetWindowTextW(desk,L"ABC");
    SendMessageW(desk,EM_SETSEL,1,2);
    const auto target=DraftTarget::read(view);
    if (target.page!=Page::Desk || target.insert(view,model,L"") ||
        target.insert(view,model,std::wstring(core::Model::noteLimit-1,L'x')) ||
        target.insert(view,model,std::wstring(L"x\0y",3))) return false;
    SendMessageW(desk,EM_SETSEL,2,2);
    if (target.insert(view,model,L"stale")) return false;
    SetWindowTextW(desk,L"XYZ");
    SendMessageW(desk,EM_SETSEL,1,2);
    if (target.insert(view,model,L"stale") || model.draft(false)!=L"XYZ") return false;
    SendMessageW(desk,EM_SETREADONLY,TRUE,0);
    const auto locked=DraftTarget::read(view);
    SendMessageW(desk,EM_SETREADONLY,FALSE,0);
    if (locked.page!=Page::History) return false;
    SendMessageW(desk,EM_SETSEL,1,2);
    const auto replacement=DraftTarget::read(view);
    view.prepare(Page::Quick);
    SetWindowTextW(view.editor(),L"Q");
    SendMessageW(view.editor(),EM_SETSEL,1,1);
    const auto quick=DraftTarget::read(view);
    auto focus=GetFocus();
    if (!replacement.insert(view,model,L"听写") || GetFocus()!=focus || view.page()!=Page::Quick ||
        view.text()!=L"Q" || model.draft(true)!=L"Q" || model.draft(false)!=L"X听写Z") return false;
    view.prepare(Page::Desk);
    if (view.text()!=L"X听写Z" || !SendMessageW(desk,EM_UNDO,0,0) || model.draft(false)!=L"XYZ") return false;
    SetWindowTextW(desk,L"");
    view.prepare(Page::History);
    if (DraftTarget::read(view).insert(view,model,L"history") ||
        !quick.insert(view,model,L"!") || view.page()!=Page::History || model.draft(true)!=L"Q!") return false;
    view.prepare(Page::Quick);
    if (view.text()!=L"Q!") return false;
    SetWindowTextW(view.editor(),L"");
    view.prepare(Page::Desk);
    return view.text().empty() && model.draft(false).empty() && model.draft(true).empty();
}

}
