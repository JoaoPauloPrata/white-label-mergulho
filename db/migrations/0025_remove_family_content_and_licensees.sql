-- Removes the family content (task 085) and the licensed school / licensee role (task 086): out of the product.
-- Destructive: apply only after the backend that no longer reads schools.kind is deployed.

delete from content_folders where section = 'family';
delete from content_categories where section = 'family';
delete from invitations where role = 'licensee';
delete from school_members where role = 'licensee';

alter table content_categories drop constraint content_categories_section_check,
    add constraint content_categories_section_check check (section in ('library', 'tools', 'updates'));
alter table content_folders drop constraint content_folders_section_check,
    add constraint content_folders_section_check check (section in ('library', 'tools', 'updates'));

alter table school_members drop constraint school_members_role_check,
    add constraint school_members_role_check check (role in ('manager', 'coordinator', 'teacher'));
alter table invitations drop constraint invitations_role_check,
    add constraint invitations_role_check check (role in ('manager', 'coordinator', 'teacher'));

alter table schools drop column kind;
