"use client"

import { type FormEvent } from "react"
import { useText } from "@/components/branding-provider"
import { FormField } from "@/components/form-field"
import { NativeSelect } from "@/components/native-select"
import { useSchoolApi } from "@/components/shell/school-context"
import { Button } from "@/components/ui/button"
import { Dialog, DialogContent, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { Input } from "@/components/ui/input"
import type { ClassGroupItem, Level, StudentProfile } from "@/lib/academics"
import { useAction } from "@/lib/use-action"
import { academicMessages } from "@/messages/academics.pt-BR"

const text = academicMessages.students
const common = academicMessages.common

/**
 * Creates a student with the first class (one transaction, task 043) or edits the data of an existing one.
 */
export function StudentDialog({ classes, levels, student, onClose }: {
  classes: ClassGroupItem[]
  levels: Level[]
  student?: StudentProfile
  onClose: () => void
}) {
  const t = useText()
  const api = useSchoolApi()
  const { run, pending, error, fieldErrors } = useAction()
  const regular = classes.filter((c) => c.isActive)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = new FormData(event.currentTarget)
    const data = {
      fullName: form.get("fullName"),
      birthDate: form.get("birthDate") || null,
      gender: form.get("gender") || null,
      levelId: form.get("levelId") || null,
      guardianName: form.get("guardianName"),
      guardianPhone: form.get("guardianPhone") || null,
      guardianEmail: form.get("guardianEmail") || null,
      specialAttention: form.get("specialAttention") === "on",
    }
    const done = student
      ? await run(() => api.put(`/api/students/${student.id}`, data), common.saved)
      : await run(() => api.post("/api/students", { student: data, classGroupId: form.get("classGroupId") }), t(text.created))
    if (done !== undefined) onClose()
  }

  const field = (name: string) => fieldErrors[`student.${name}`] ?? fieldErrors[name]

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90svh] overflow-y-auto sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>{student ? text.edit : t(text.create)}</DialogTitle>
        </DialogHeader>
        <form onSubmit={submit} className="flex flex-col gap-4" noValidate>
          <FormField id="st-name" label={text.fullName} error={field("fullName")}>
            {(p) => <Input {...p} name="fullName" required maxLength={200} defaultValue={student?.fullName} className="h-11 text-base" />}
          </FormField>
          <div className="grid gap-3 sm:grid-cols-2">
            <FormField id="st-birth" label={text.birthDate}>
              {(p) => <Input {...p} name="birthDate" type="date" defaultValue={student?.birthDate ?? ""} className="h-11 text-base" />}
            </FormField>
            <FormField id="st-gender" label={text.gender}>
              {(p) => (
                <NativeSelect {...p} name="gender" defaultValue={student?.gender ?? ""}>
                  <option value="">{text.noGender}</option>
                  <option value="female">{text.genders.female}</option>
                  <option value="male">{text.genders.male}</option>
                  <option value="other">{text.genders.other}</option>
                </NativeSelect>
              )}
            </FormField>
          </div>
          <FormField id="st-level" label={t(text.level)}>
            {(p) => (
              <NativeSelect {...p} name="levelId" defaultValue={student?.levelId ?? ""}>
                <option value="">{t(academicMessages.level.none)}</option>
                {levels.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}
              </NativeSelect>
            )}
          </FormField>
          {!student && (
            <FormField id="st-class" label={t(text.classGroup)}>
              {(p) => (
                <NativeSelect {...p} name="classGroupId" required defaultValue={regular.find((c) => c.holding === "pendingDistribution")?.id}>
                  {regular.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
                </NativeSelect>
              )}
            </FormField>
          )}
          <fieldset className="flex flex-col gap-3 rounded-md border p-3">
            <legend className="px-1 text-sm font-medium">{t(text.guardian)}</legend>
            <FormField id="st-guardian" label={t(text.guardianName)} error={field("guardianName")}>
              {(p) => <Input {...p} name="guardianName" required maxLength={200} defaultValue={student?.guardian?.name} className="h-11 text-base" />}
            </FormField>
            <FormField id="st-guardian-phone" label={t(text.guardianPhone)}>
              {(p) => <Input {...p} name="guardianPhone" type="tel" inputMode="tel" defaultValue={student?.guardian?.phone ?? ""} className="h-11 text-base" />}
            </FormField>
            <FormField id="st-guardian-email" label={t(text.guardianEmail)}>
              {(p) => <Input {...p} name="guardianEmail" type="email" inputMode="email" defaultValue={student?.guardian?.email ?? ""} className="h-11 text-base" />}
            </FormField>
          </fieldset>
          <label className="flex min-h-11 items-start gap-3">
            <input type="checkbox" name="specialAttention" defaultChecked={student?.specialAttention} className="mt-1 size-5" />
            <span className="flex flex-col">
              <span>{text.specialAttention}</span>
              <span className="text-sm text-muted-foreground">{t(text.specialAttentionHelp)}</span>
            </span>
          </label>
          {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
          <DialogFooter>
            <Button type="button" variant="outline" className="h-11" onClick={onClose}>{common.cancel}</Button>
            <Button type="submit" className="h-11" disabled={pending}>{pending ? common.saving : common.save}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  )
}
