-- =========================================================================
-- EKMEKÇİ — SUPABASE V2 GÜNCELLEME (KÜSÜRAT SİLME + PERSONEL/KASİYER + İŞLEM GÜNLÜĞÜ)
-- =========================================================================
-- Mevcut canlı verileri bozmadan güvenle tekrar tekrar çalıştırılabilir (idempotent).
-- =========================================================================

-- 1. Küsürat silme sütunları (Tahsilat & Tedarikçi Ödeme)
alter table public.tahsilat add column if not exists kusurat_silinen numeric not null default 0;
alter table public.tedarikci_odeme add column if not exists kusurat_silinen numeric not null default 0;

-- 2. Kapsamlı İşlem Günlüğü sütunları & indeksleri (degisiklik_bildirimi)
alter table public.degisiklik_bildirimi add column if not exists rol text not null default '';
alter table public.degisiklik_bildirimi add column if not exists modul text not null default 'Servis';
alter table public.degisiklik_bildirimi add column if not exists kritik_mi boolean not null default true;

create index if not exists idx_bildirim_isletme_tarih on public.degisiklik_bildirimi(isletme_id, islem_tarihi desc);
create index if not exists idx_bildirim_isletme_guncelleme on public.degisiklik_bildirimi(isletme_id, guncellenme_tarihi);

-- 3. Çoklu İsimli Personel Hesapları (Servisçi + Kasiyer)
create table if not exists public.personel_hesap (
    sync_id text primary key,
    isletme_id text not null references public.isletmeler(isletme_id) on delete cascade,
    rol text not null check (rol in ('Servisci', 'Kasiyer')),
    ad text not null,
    kod text not null unique,
    oturum_token text not null default encode(gen_random_bytes(24), 'hex'),
    oturum_aktif boolean not null default false,
    aktif_mi boolean not null default true,
    -- Servisçi Yetkileri (10)
    yetki_satis_iade boolean not null default true,
    yetki_tahsilat boolean not null default true,
    yetki_kusurat_sil boolean not null default true,
    yetki_gecmis_degistir boolean not null default true,
    yetki_kontrol_rapor boolean not null default true,
    yetki_musteri_yonetim boolean not null default true,
    yetki_devreden_borc boolean not null default true,
    yetki_fiyat_degistir boolean not null default true,
    yetki_zam_yap boolean not null default true,
    yetki_urun_yonetim boolean not null default true,
    -- Kasiyer Yetkileri (12 — yetki_kusurat_sil ve yetki_gecmis_degistir ortak)
    yetki_tezgah_gelir boolean not null default true,
    yetki_gelen_urun boolean not null default true,
    yetki_tedarikci_odeme boolean not null default true,
    yetki_tedarikci_yonetim boolean not null default true,
    yetki_tedarikci_fiyat boolean not null default true,
    yetki_kasa_urun_yonetim boolean not null default true,
    yetki_calisan boolean not null default true,
    yetki_gider boolean not null default true,
    yetki_veresiye boolean not null default true,
    yetki_kasa_kontrol boolean not null default true,
    son_giris_tarihi timestamptz,
    guncellenme_tarihi timestamptz not null default now()
);

create index if not exists idx_personel_isletme_rol on public.personel_hesap(isletme_id, rol);
create index if not exists idx_personel_token on public.personel_hesap(oturum_token);

alter table public.personel_hesap enable row level security;
revoke all on public.personel_hesap from anon, authenticated;

-- 4. Güncel Token Doğrulama Fonksiyonları (Patron + Servisçi + Kasiyer)
create or replace function public.ekmekci_uyesi_mi(p_isletme_id text)
returns boolean
language sql
security definer
set search_path = public
stable
as $$
    select exists (
        select 1 from public.isletmeler
        where isletme_id = p_isletme_id
          and (
              (patron_token = public.ekmekci_token() and length(patron_token) >= 16)
              or (servis_token = public.ekmekci_token() and length(servis_token) >= 16)
          )
    )
    or exists (
        select 1 from public.personel_hesap
        where isletme_id = p_isletme_id
          and rol = 'Servisci'
          and aktif_mi = true
          and oturum_aktif = true
          and oturum_token = public.ekmekci_token()
          and length(oturum_token) >= 16
    );
$$;

create or replace function public.ekmekci_kasa_erisimi_mi(p_isletme_id text)
returns boolean
language sql
security definer
set search_path = public
stable
as $$
    select public.ekmekci_patron_mu(p_isletme_id)
    or exists (
        select 1 from public.personel_hesap
        where isletme_id = p_isletme_id
          and rol = 'Kasiyer'
          and aktif_mi = true
          and oturum_aktif = true
          and oturum_token = public.ekmekci_token()
          and length(oturum_token) >= 16
    );
$$;

create or replace function public.ekmekci_herhangi_uye_mi(p_isletme_id text)
returns boolean
language sql
security definer
set search_path = public
stable
as $$
    select public.ekmekci_uyesi_mi(p_isletme_id)
        or public.ekmekci_kasa_erisimi_mi(p_isletme_id);
$$;

-- 5. RLS Politikalarını Güncelle
-- Ana Kasa tabloları: Patron veya aktif Kasiyer erişebilir (Servisçi ASLA erişemez)
do $$
declare
    t text;
begin
    foreach t in array array[
        'gunluk_kasa_gelir', 'kasa_urun_cesidi', 'kasa_urun', 'tedarikci',
        'tedarikci_urun_ayar', 'tedarikci_fiyat_gecmisi', 'gelen_urun_kayit',
        'tedarikci_odeme', 'calisan', 'calisan_odeme', 'gider_kategorisi', 'gider_kaydi',
        'veresiye_kisi', 'veresiye_hareket'
    ] loop
        execute format('drop policy if exists "ekmekci_patron_erisim" on public.%I;', t);
        execute format('drop policy if exists "ekmekci_kasa_erisim" on public.%I;', t);
        execute format(
            'create policy "ekmekci_kasa_erisim" on public.%I for all to anon, authenticated using (public.ekmekci_kasa_erisimi_mi(isletme_id)) with check (public.ekmekci_kasa_erisimi_mi(isletme_id));',
            t
        );
    end loop;
end $$;

-- Paylaşılan silinen_kayitlar tablosu: Patron, Servisçi ve Kasiyer erişebilir
drop policy if exists "ekmekci_uye_erisim" on public.silinen_kayitlar;
drop policy if exists "ekmekci_ortak_erisim" on public.silinen_kayitlar;
create policy "ekmekci_ortak_erisim" on public.silinen_kayitlar
for all to anon, authenticated
using (public.ekmekci_herhangi_uye_mi(isletme_id))
with check (public.ekmekci_herhangi_uye_mi(isletme_id));

-- GÜVENLİK: degisiklik_bildirimi tablosu (append-only personel logları!)
-- Patron tam erişim (okuma/okundu işaretleme/silme), Servisçi & Kasiyer SADECE YENİ LOG EKLEYEBİLİR (silemez/değiştiremez/patron loglarını okuyamaz!)
drop policy if exists "ekmekci_uye_erisim" on public.degisiklik_bildirimi;
drop policy if exists "ekmekci_ortak_erisim" on public.degisiklik_bildirimi;
drop policy if exists "ekmekci_bildirim_patron" on public.degisiklik_bildirimi;
drop policy if exists "ekmekci_bildirim_personel_ekle" on public.degisiklik_bildirimi;

create policy "ekmekci_bildirim_patron" on public.degisiklik_bildirimi
for all to anon, authenticated
using (public.ekmekci_patron_mu(isletme_id))
with check (public.ekmekci_patron_mu(isletme_id));

create policy "ekmekci_bildirim_personel_ekle" on public.degisiklik_bildirimi
for insert to anon, authenticated
with check (public.ekmekci_herhangi_uye_mi(isletme_id));

-- Kasiyer Günlük Kasa ekranında servis tahsilat toplamını görebilsin (salt okunur SELECT)
drop policy if exists "ekmekci_kasiyer_tahsilat_oku" on public.tahsilat;
create policy "ekmekci_kasiyer_tahsilat_oku"
on public.tahsilat
for select
to anon, authenticated
using (public.ekmekci_kasa_erisimi_mi(isletme_id));

-- 6. Yeni Personel Yardımcı + RPC Fonksiyonları
create or replace function public.ekmekci_personel_json(p public.personel_hesap, p_token_dahil boolean default false)
returns jsonb
language plpgsql
stable
set search_path = public
as $$
declare
    v_res jsonb;
begin
    v_res := jsonb_build_object(
        'sync_id', p.sync_id,
        'isletme_id', p.isletme_id,
        'rol', p.rol,
        'ad', p.ad,
        'kod', p.kod,
        'oturum_aktif', p.oturum_aktif,
        'aktif_mi', p.aktif_mi,
        'yetki_satis_iade', p.yetki_satis_iade,
        'yetki_tahsilat', p.yetki_tahsilat,
        'yetki_kusurat_sil', p.yetki_kusurat_sil,
        'yetki_gecmis_degistir', p.yetki_gecmis_degistir,
        'yetki_kontrol_rapor', p.yetki_kontrol_rapor,
        'yetki_musteri_yonetim', p.yetki_musteri_yonetim,
        'yetki_devreden_borc', p.yetki_devreden_borc,
        'yetki_fiyat_degistir', p.yetki_fiyat_degistir,
        'yetki_zam_yap', p.yetki_zam_yap,
        'yetki_urun_yonetim', p.yetki_urun_yonetim,
        'yetki_tezgah_gelir', p.yetki_tezgah_gelir,
        'yetki_gelen_urun', p.yetki_gelen_urun,
        'yetki_tedarikci_odeme', p.yetki_tedarikci_odeme,
        'yetki_tedarikci_yonetim', p.yetki_tedarikci_yonetim,
        'yetki_tedarikci_fiyat', p.yetki_tedarikci_fiyat,
        'yetki_kasa_urun_yonetim', p.yetki_kasa_urun_yonetim,
        'yetki_calisan', p.yetki_calisan,
        'yetki_gider', p.yetki_gider,
        'yetki_veresiye', p.yetki_veresiye,
        'yetki_kasa_kontrol', p.yetki_kasa_kontrol,
        'son_giris_tarihi', p.son_giris_tarihi,
        'guncellenme_tarihi', p.guncellenme_tarihi
    );
    if p_token_dahil then
        v_res := v_res || jsonb_build_object('oturum_token', p.oturum_token);
    end if;
    return v_res;
end;
$$;

create or replace function public.ekmekci_yeni_kod_uret(p_onek text)
returns text
language plpgsql
security definer
set search_path = public, extensions
as $$
declare
    v_kod text;
    v_hex text;
begin
    loop
        v_hex := upper(encode(gen_random_bytes(5), 'hex'));
        v_kod := upper(p_onek) || '-' || substr(v_hex, 1, 4) || '-' || substr(v_hex, 5, 4);
        exit when not exists (select 1 from public.personel_hesap where upper(trim(kod)) = v_kod)
              and not exists (select 1 from public.isletmeler where upper(trim(servis_kodu)) = v_kod);
    end loop;
    return v_kod;
end;
$$;

-- Tek "Personel Girişi" RPC'si (kod bazlı aktiflik kontrolü + geriye dönük eski servis_kodu desteği)
create or replace function public.rpc_personel_giris(p_kod text)
returns jsonb
language plpgsql
security definer
set search_path = public, extensions
as $$
declare
    v_p public.personel_hesap%rowtype;
    v_isl public.isletmeler%rowtype;
    v_temiz text := upper(trim(coalesce(p_kod, '')));
begin
    if length(v_temiz) < 4 then
        return jsonb_build_object('ok', false, 'hata', 'Geçerli bir personel kodu girin.');
    end if;

    select * into v_p
    from public.personel_hesap
    where upper(trim(kod)) = v_temiz
    for update;

    if found then
        if not v_p.aktif_mi then
            return jsonb_build_object('ok', false, 'hata', 'Bu personel kodu patron tarafından pasif yapılmış.');
        end if;
        if v_p.oturum_aktif then
            return jsonb_build_object('ok', false, 'hata', 'Bu kod şu an aktif kullanımda! Aynı kodla aynı anda tek kişi giriş yapabilir. Cihaz değiştiyse patronun bu kişinin kodunu yenilemesi gerekir.');
        end if;

        select * into v_isl from public.isletmeler where isletme_id = v_p.isletme_id limit 1;
        if not found then
            return jsonb_build_object('ok', false, 'hata', 'Bağlı işletme bulunamadı.');
        end if;

        update public.personel_hesap
        set oturum_aktif = true,
            son_giris_tarihi = now(),
            guncellenme_tarihi = now()
        where sync_id = v_p.sync_id
        returning * into v_p;

        return jsonb_build_object(
            'ok', true,
            'firin_adi', v_isl.firin_adi,
            'personel', public.ekmekci_personel_json(v_p, true)
        );
    end if;

    -- Eski tip işletme genel servis kodu (geriye dönük uyumluluk)
    select * into v_isl
    from public.isletmeler
    where upper(trim(servis_kodu)) = v_temiz
    limit 1;

    if found then
        return jsonb_build_object(
            'ok', true,
            'eski_kod_mu', true,
            'firin_adi', v_isl.firin_adi,
            'personel', jsonb_build_object(
                'sync_id', '',
                'isletme_id', v_isl.isletme_id,
                'rol', 'Servisci',
                'ad', 'Servisçi',
                'kod', v_isl.servis_kodu,
                'oturum_token', v_isl.servis_token,
                'oturum_aktif', true,
                'aktif_mi', true,
                'yetki_satis_iade', true,
                'yetki_tahsilat', true,
                'yetki_kusurat_sil', true,
                'yetki_gecmis_degistir', v_isl.yetki_gecmis_degistir,
                'yetki_kontrol_rapor', v_isl.yetki_kontrol_rapor,
                'yetki_musteri_yonetim', v_isl.yetki_musteri_yonetim,
                'yetki_devreden_borc', v_isl.yetki_musteri_yonetim,
                'yetki_fiyat_degistir', v_isl.yetki_fiyat_degistir,
                'yetki_zam_yap', v_isl.yetki_zam_yap,
                'yetki_urun_yonetim', v_isl.yetki_urun_yonetim
            )
        );
    end if;

    return jsonb_build_object('ok', false, 'hata', 'Bu koda ait bir personel veya fırın bulunamadı. Kodu kontrol edin.');
end;
$$;

-- Personel çıkış yaptığında kodunu tekrar girişe serbest bırak
create or replace function public.rpc_personel_cikis(p_isletme_id text)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
begin
    update public.personel_hesap
    set oturum_aktif = false,
        guncellenme_tarihi = now()
    where isletme_id = p_isletme_id
      and oturum_token = public.ekmekci_token()
      and length(oturum_token) >= 16;

    return jsonb_build_object('ok', true);
end;
$$;

-- Personel oturum + yetki senkronizasyonu
create or replace function public.rpc_personel_durum_getir(p_isletme_id text)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
    v_p public.personel_hesap%rowtype;
    v_isl public.isletmeler%rowtype;
begin
    select * into v_p
    from public.personel_hesap
    where isletme_id = p_isletme_id
      and oturum_token = public.ekmekci_token()
      and length(oturum_token) >= 16
    limit 1;

    if found then
        if not v_p.aktif_mi or not v_p.oturum_aktif then
            return jsonb_build_object('ok', false, 'kod_iptal', true);
        end if;
        select * into v_isl from public.isletmeler where isletme_id = p_isletme_id limit 1;
        return jsonb_build_object(
            'ok', true,
            'firin_adi', coalesce(v_isl.firin_adi, ''),
            'personel', public.ekmekci_personel_json(v_p, false)
        );
    end if;

    -- Geriye dönük eski servis_token kontrolü
    select * into v_isl
    from public.isletmeler
    where isletme_id = p_isletme_id
      and servis_token = public.ekmekci_token()
      and length(servis_token) >= 16
    limit 1;

    if found then
        return jsonb_build_object(
            'ok', true,
            'firin_adi', v_isl.firin_adi,
            'personel', jsonb_build_object(
                'sync_id', '',
                'isletme_id', v_isl.isletme_id,
                'rol', 'Servisci',
                'ad', 'Servisçi',
                'kod', v_isl.servis_kodu,
                'oturum_aktif', true,
                'aktif_mi', true,
                'yetki_satis_iade', true,
                'yetki_tahsilat', true,
                'yetki_kusurat_sil', true,
                'yetki_gecmis_degistir', v_isl.yetki_gecmis_degistir,
                'yetki_kontrol_rapor', v_isl.yetki_kontrol_rapor,
                'yetki_musteri_yonetim', v_isl.yetki_musteri_yonetim,
                'yetki_devreden_borc', v_isl.yetki_musteri_yonetim,
                'yetki_fiyat_degistir', v_isl.yetki_fiyat_degistir,
                'yetki_zam_yap', v_isl.yetki_zam_yap,
                'yetki_urun_yonetim', v_isl.yetki_urun_yonetim
            )
        );
    end if;

    return jsonb_build_object('ok', false, 'kod_iptal', true);
end;
$$;

-- Patron: Personel listele
create or replace function public.rpc_personel_listele(p_isletme_id text, p_rol text default null)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
    v_liste jsonb;
begin
    if not public.ekmekci_patron_mu(p_isletme_id) then
        return jsonb_build_object('ok', false, 'hata', 'Yetkisiz işlem: geçersiz patron oturumu.');
    end if;

    select coalesce(jsonb_agg(public.ekmekci_personel_json(p, false) order by p.aktif_mi desc, lower(p.ad)), '[]'::jsonb)
    into v_liste
    from public.personel_hesap p
    where p.isletme_id = p_isletme_id
      and (p_rol is null or p_rol = '' or p.rol = p_rol);

    return jsonb_build_object('ok', true, 'liste', v_liste);
end;
$$;

-- Patron: Personel ekle veya yetkilerini/bilgilerini güncelle
create or replace function public.rpc_personel_kaydet(p_isletme_id text, p_veri jsonb)
returns jsonb
language plpgsql
security definer
set search_path = public, extensions
as $$
declare
    v_id text := trim(coalesce(p_veri ->> 'sync_id', ''));
    v_rol text := trim(coalesce(p_veri ->> 'rol', 'Servisci'));
    v_ad text := trim(coalesce(p_veri ->> 'ad', ''));
    v_kod text;
    v_row public.personel_hesap%rowtype;
begin
    if not public.ekmekci_patron_mu(p_isletme_id) then
        return jsonb_build_object('ok', false, 'hata', 'Yetkisiz işlem: geçersiz patron oturumu.');
    end if;

    if v_rol not in ('Servisci', 'Kasiyer') then
        return jsonb_build_object('ok', false, 'hata', 'Geçersiz rol.');
    end if;

    if length(v_ad) < 2 or length(v_ad) > 80 then
        return jsonb_build_object('ok', false, 'hata', 'Personel adı 2 ile 80 karakter arasında olmalıdır.');
    end if;

    if v_id <> '' and exists (select 1 from public.personel_hesap where sync_id = v_id and isletme_id = p_isletme_id) then
        update public.personel_hesap
        set ad = v_ad,
            aktif_mi = coalesce((p_veri ->> 'aktif_mi')::boolean, aktif_mi),
            yetki_satis_iade = coalesce((p_veri ->> 'yetki_satis_iade')::boolean, yetki_satis_iade),
            yetki_tahsilat = coalesce((p_veri ->> 'yetki_tahsilat')::boolean, yetki_tahsilat),
            yetki_kusurat_sil = coalesce((p_veri ->> 'yetki_kusurat_sil')::boolean, yetki_kusurat_sil),
            yetki_gecmis_degistir = coalesce((p_veri ->> 'yetki_gecmis_degistir')::boolean, yetki_gecmis_degistir),
            yetki_kontrol_rapor = coalesce((p_veri ->> 'yetki_kontrol_rapor')::boolean, yetki_kontrol_rapor),
            yetki_musteri_yonetim = coalesce((p_veri ->> 'yetki_musteri_yonetim')::boolean, yetki_musteri_yonetim),
            yetki_devreden_borc = coalesce((p_veri ->> 'yetki_devreden_borc')::boolean, yetki_devreden_borc),
            yetki_fiyat_degistir = coalesce((p_veri ->> 'yetki_fiyat_degistir')::boolean, yetki_fiyat_degistir),
            yetki_zam_yap = coalesce((p_veri ->> 'yetki_zam_yap')::boolean, yetki_zam_yap),
            yetki_urun_yonetim = coalesce((p_veri ->> 'yetki_urun_yonetim')::boolean, yetki_urun_yonetim),
            yetki_tezgah_gelir = coalesce((p_veri ->> 'yetki_tezgah_gelir')::boolean, yetki_tezgah_gelir),
            yetki_gelen_urun = coalesce((p_veri ->> 'yetki_gelen_urun')::boolean, yetki_gelen_urun),
            yetki_tedarikci_odeme = coalesce((p_veri ->> 'yetki_tedarikci_odeme')::boolean, yetki_tedarikci_odeme),
            yetki_tedarikci_yonetim = coalesce((p_veri ->> 'yetki_tedarikci_yonetim')::boolean, yetki_tedarikci_yonetim),
            yetki_tedarikci_fiyat = coalesce((p_veri ->> 'yetki_tedarikci_fiyat')::boolean, yetki_tedarikci_fiyat),
            yetki_kasa_urun_yonetim = coalesce((p_veri ->> 'yetki_kasa_urun_yonetim')::boolean, yetki_kasa_urun_yonetim),
            yetki_calisan = coalesce((p_veri ->> 'yetki_calisan')::boolean, yetki_calisan),
            yetki_gider = coalesce((p_veri ->> 'yetki_gider')::boolean, yetki_gider),
            yetki_veresiye = coalesce((p_veri ->> 'yetki_veresiye')::boolean, yetki_veresiye),
            yetki_kasa_kontrol = coalesce((p_veri ->> 'yetki_kasa_kontrol')::boolean, yetki_kasa_kontrol),
            guncellenme_tarihi = now()
        where sync_id = v_id and isletme_id = p_isletme_id
        returning * into v_row;
    else
        if v_id = '' then
            v_id := replace(gen_random_uuid()::text, '-', '');
        end if;
        v_kod := public.ekmekci_yeni_kod_uret(case when v_rol = 'Kasiyer' then 'KSY' else 'SRV' end);

        insert into public.personel_hesap (
            sync_id, isletme_id, rol, ad, kod, oturum_token, oturum_aktif, aktif_mi,
            yetki_satis_iade, yetki_tahsilat, yetki_kusurat_sil, yetki_gecmis_degistir,
            yetki_kontrol_rapor, yetki_musteri_yonetim, yetki_devreden_borc,
            yetki_fiyat_degistir, yetki_zam_yap, yetki_urun_yonetim,
            yetki_tezgah_gelir, yetki_gelen_urun, yetki_tedarikci_odeme,
            yetki_tedarikci_yonetim, yetki_tedarikci_fiyat, yetki_kasa_urun_yonetim,
            yetki_calisan, yetki_gider, yetki_veresiye, yetki_kasa_kontrol,
            guncellenme_tarihi
        ) values (
            v_id, p_isletme_id, v_rol, v_ad, v_kod, encode(gen_random_bytes(24), 'hex'), false, true,
            coalesce((p_veri ->> 'yetki_satis_iade')::boolean, true),
            coalesce((p_veri ->> 'yetki_tahsilat')::boolean, true),
            coalesce((p_veri ->> 'yetki_kusurat_sil')::boolean, true),
            coalesce((p_veri ->> 'yetki_gecmis_degistir')::boolean, true),
            coalesce((p_veri ->> 'yetki_kontrol_rapor')::boolean, true),
            coalesce((p_veri ->> 'yetki_musteri_yonetim')::boolean, true),
            coalesce((p_veri ->> 'yetki_devreden_borc')::boolean, true),
            coalesce((p_veri ->> 'yetki_fiyat_degistir')::boolean, true),
            coalesce((p_veri ->> 'yetki_zam_yap')::boolean, true),
            coalesce((p_veri ->> 'yetki_urun_yonetim')::boolean, true),
            coalesce((p_veri ->> 'yetki_tezgah_gelir')::boolean, true),
            coalesce((p_veri ->> 'yetki_gelen_urun')::boolean, true),
            coalesce((p_veri ->> 'yetki_tedarikci_odeme')::boolean, true),
            coalesce((p_veri ->> 'yetki_tedarikci_yonetim')::boolean, true),
            coalesce((p_veri ->> 'yetki_tedarikci_fiyat')::boolean, true),
            coalesce((p_veri ->> 'yetki_kasa_urun_yonetim')::boolean, true),
            coalesce((p_veri ->> 'yetki_calisan')::boolean, true),
            coalesce((p_veri ->> 'yetki_gider')::boolean, true),
            coalesce((p_veri ->> 'yetki_veresiye')::boolean, true),
            coalesce((p_veri ->> 'yetki_kasa_kontrol')::boolean, true),
            now()
        )
        returning * into v_row;
    end if;

    return jsonb_build_object('ok', true, 'personel', public.ekmekci_personel_json(v_row, false));
end;
$$;

-- Patron: Kodu yenile (eski oturumu anında kapatır, yeni cihaz girişine açar)
create or replace function public.rpc_personel_kod_yenile(p_isletme_id text, p_personel_id text)
returns jsonb
language plpgsql
security definer
set search_path = public, extensions
as $$
declare
    v_row public.personel_hesap%rowtype;
    v_onek text;
    v_yeni_kod text;
begin
    if not public.ekmekci_patron_mu(p_isletme_id) then
        return jsonb_build_object('ok', false, 'hata', 'Yetkisiz işlem: geçersiz patron oturumu.');
    end if;

    select * into v_row from public.personel_hesap where sync_id = p_personel_id and isletme_id = p_isletme_id;
    if not found then
        return jsonb_build_object('ok', false, 'hata', 'Personel bulunamadı.');
    end if;

    v_onek := case when v_row.rol = 'Kasiyer' then 'KSY' else 'SRV' end;
    v_yeni_kod := public.ekmekci_yeni_kod_uret(v_onek);

    update public.personel_hesap
    set kod = v_yeni_kod,
        oturum_token = encode(gen_random_bytes(24), 'hex'),
        oturum_aktif = false,
        guncellenme_tarihi = now()
    where sync_id = p_personel_id and isletme_id = p_isletme_id
    returning * into v_row;

    return jsonb_build_object('ok', true, 'personel', public.ekmekci_personel_json(v_row, false));
end;
$$;

-- Patron: Personel sil
create or replace function public.rpc_personel_sil(p_isletme_id text, p_personel_id text)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
begin
    if not public.ekmekci_patron_mu(p_isletme_id) then
        return jsonb_build_object('ok', false, 'hata', 'Yetkisiz işlem: geçersiz patron oturumu.');
    end if;

    delete from public.personel_hesap
    where sync_id = p_personel_id and isletme_id = p_isletme_id;

    return jsonb_build_object('ok', true);
end;
$$;

-- Patron: 90 günden eski işlem günlüğü kayıtlarını temizle
create or replace function public.rpc_eski_loglari_temizle(p_isletme_id text, p_gun integer default 90)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
    v_silinen integer;
begin
    if not public.ekmekci_patron_mu(p_isletme_id) then
        return jsonb_build_object('ok', false, 'hata', 'Yetkisiz işlem.');
    end if;

    delete from public.degisiklik_bildirimi
    where isletme_id = p_isletme_id
      and islem_tarihi < now() - make_interval(days => greatest(coalesce(p_gun, 90), 7));

    get diagnostics v_silinen = row_count;
    return jsonb_build_object('ok', true, 'silinen', v_silinen);
end;
$$;

-- Yetki izinleri (RPC'ler)
grant execute on function public.rpc_personel_giris(text) to anon, authenticated;
grant execute on function public.rpc_personel_cikis(text) to anon, authenticated;
grant execute on function public.rpc_personel_durum_getir(text) to anon, authenticated;
grant execute on function public.rpc_personel_listele(text, text) to anon, authenticated;
grant execute on function public.rpc_personel_kaydet(text, jsonb) to anon, authenticated;
grant execute on function public.rpc_personel_kod_yenile(text, text) to anon, authenticated;
grant execute on function public.rpc_personel_sil(text, text) to anon, authenticated;
grant execute on function public.rpc_eski_loglari_temizle(text, integer) to anon, authenticated;

-- =========================================================================
-- 7. EK GÜVENLİK SERTLEŞTİRME (BRUTE-FORCE KİLİDİ, SHA256, KÜSÜRAT CHECK, İNCE RLS)
-- =========================================================================

-- 7A. Yama paketi SHA-256 doğrulama sütunu
alter table public.uygulama_surum add column if not exists yama_sha256 text not null default '';

-- 7B. Veritabanı düzeyinde küsürat üst sınır garantisi (0..5 TL)
do $$
begin
    if not exists (select 1 from pg_constraint where conname = 'chk_tahsilat_kusurat_sinir') then
        alter table public.tahsilat add constraint chk_tahsilat_kusurat_sinir check (kusurat_silinen >= 0 and kusurat_silinen <= 5);
    end if;
    if not exists (select 1 from pg_constraint where conname = 'chk_ted_odeme_kusurat_sinir') then
        alter table public.tedarikci_odeme add constraint chk_ted_odeme_kusurat_sinir check (kusurat_silinen >= 0 and kusurat_silinen <= 5);
    end if;
end $$;

-- 7C. Brute-Force (Kaba Kuvvet) Giriş Kilidi Tablosu (doğrudan erişime TAMAMEN KAPALI)
create table if not exists public.giris_deneme (
    anahtar text primary key,
    hatali_sayisi integer not null default 0,
    kilit_bitis timestamptz,
    son_deneme timestamptz not null default now()
);
alter table public.giris_deneme enable row level security;
revoke all on public.giris_deneme from public, anon, authenticated;

create or replace function public.ekmekci_giris_kilitli_mi(p_anahtar text)
returns boolean
language plpgsql
security definer
set search_path = public
as $$
declare
    v_kilit timestamptz;
begin
    select kilit_bitis into v_kilit from public.giris_deneme where anahtar = p_anahtar;
    return v_kilit is not null and v_kilit > now();
end;
$$;

create or replace function public.ekmekci_giris_hatali_kaydet(p_anahtar text)
returns void
language plpgsql
security definer
set search_path = public
as $$
declare
    v_say integer;
begin
    insert into public.giris_deneme (anahtar, hatali_sayisi, kilit_bitis, son_deneme)
    values (p_anahtar, 1, null, now())
    on conflict (anahtar) do update
    set hatali_sayisi = case
            when public.giris_deneme.son_deneme < now() - interval '15 minutes' then 1
            else public.giris_deneme.hatali_sayisi + 1
        end,
        kilit_bitis = case
            when (case when public.giris_deneme.son_deneme < now() - interval '15 minutes' then 1 else public.giris_deneme.hatali_sayisi + 1 end) >= 5
                then now() + interval '5 minutes'
            else null
        end,
        son_deneme = now();
end;
$$;

create or replace function public.ekmekci_giris_temizle(p_anahtar text)
returns void
language plpgsql
security definer
set search_path = public
as $$
begin
    delete from public.giris_deneme where anahtar = p_anahtar;
end;
$$;

-- 7D. Sertleştirilmiş Patron Girişi (Brute-force korumalı + tek tip hata mesajı -> fırın adı taraması kapalı)
create or replace function public.rpc_patron_giris(
    p_firin_adi text,
    p_patron_pin_hash text
)
returns jsonb
language plpgsql
security definer
set search_path = public
as $$
declare
    v_row public.isletmeler%rowtype;
    v_anahtar text := 'patron:' || left(lower(trim(coalesce(p_firin_adi, ''))), 80);
begin
    if public.ekmekci_giris_kilitli_mi(v_anahtar) then
        return jsonb_build_object('ok', false, 'hata', 'Çok fazla hatalı deneme yapıldı. Lütfen 5 dakika sonra tekrar deneyin.');
    end if;

    select * into v_row
    from public.isletmeler
    where lower(trim(firin_adi)) = lower(trim(p_firin_adi))
    limit 1;

    if not found or v_row.patron_pin_hash <> p_patron_pin_hash then
        perform public.ekmekci_giris_hatali_kaydet(v_anahtar);
        return jsonb_build_object('ok', false, 'hata', 'Fırın adı veya patron şifresi hatalı.');
    end if;

    perform public.ekmekci_giris_temizle(v_anahtar);

    return jsonb_build_object(
        'ok', true,
        'isletme_id', v_row.isletme_id,
        'firin_adi', v_row.firin_adi,
        'servis_kodu', v_row.servis_kodu,
        'oturum_token', v_row.patron_token,
        'yetki_gecmis_degistir', v_row.yetki_gecmis_degistir,
        'yetki_zam_yap', v_row.yetki_zam_yap,
        'yetki_fiyat_degistir', v_row.yetki_fiyat_degistir,
        'yetki_musteri_yonetim', v_row.yetki_musteri_yonetim,
        'yetki_urun_yonetim', v_row.yetki_urun_yonetim,
        'yetki_kontrol_rapor', v_row.yetki_kontrol_rapor
    );
end;
$$;

-- 7E. İç yardımcı fonksiyonlardan dışarıya (PUBLIC/anon/authenticated) doğrudan çağrı iznini kaldır
revoke all on function public.ekmekci_yeni_kod_uret(text) from public, anon, authenticated;
revoke all on function public.ekmekci_personel_json(public.personel_hesap, boolean) from public, anon, authenticated;
revoke all on function public.ekmekci_giris_kilitli_mi(text) from public, anon, authenticated;
revoke all on function public.ekmekci_giris_hatali_kaydet(text) from public, anon, authenticated;
revoke all on function public.ekmekci_giris_temizle(text) from public, anon, authenticated;

-- 7F. Kritik alt-yetkilerin SUNUCU (RLS) tarafında da zorunlu kılınması
create or replace function public.ekmekci_personel_yetkili_mi(p_isletme_id text, p_rol text, p_yetki text)
returns boolean
language sql
security definer
set search_path = public
stable
as $$
    select public.ekmekci_patron_mu(p_isletme_id)
    or (
        p_rol = 'Servisci' and exists (
            select 1 from public.isletmeler
            where isletme_id = p_isletme_id
              and servis_token = public.ekmekci_token()
              and length(servis_token) >= 16
              and case p_yetki
                  when 'fiyat_zam' then (yetki_fiyat_degistir or yetki_zam_yap)
                  else true
              end
        )
    )
    or exists (
        select 1 from public.personel_hesap
        where isletme_id = p_isletme_id
          and rol = p_rol
          and aktif_mi = true
          and oturum_aktif = true
          and oturum_token = public.ekmekci_token()
          and length(oturum_token) >= 16
          and case p_yetki
              when 'fiyat_zam' then (yetki_fiyat_degistir or yetki_zam_yap)
              when 'tedarikci_fiyat' then yetki_tedarikci_fiyat
              when 'calisan' then yetki_calisan
              when 'gider' then yetki_gider
              when 'veresiye' then yetki_veresiye
              else true
          end
    );
$$;

-- Fiyat geçmişi yazma koruması (Servisçi zam/fiyat yetkisi yoksa yazamaz; okuyabilir)
drop policy if exists "ekmekci_uye_erisim" on public.musteri_fiyat_gecmisi;
drop policy if exists "ekmekci_mfiyat_oku" on public.musteri_fiyat_gecmisi;
drop policy if exists "ekmekci_mfiyat_yaz" on public.musteri_fiyat_gecmisi;
create policy "ekmekci_mfiyat_oku" on public.musteri_fiyat_gecmisi for select to anon, authenticated using (public.ekmekci_uyesi_mi(isletme_id));
create policy "ekmekci_mfiyat_yaz" on public.musteri_fiyat_gecmisi for all to anon, authenticated
using (public.ekmekci_personel_yetkili_mi(isletme_id, 'Servisci', 'fiyat_zam'))
with check (public.ekmekci_personel_yetkili_mi(isletme_id, 'Servisci', 'fiyat_zam'));

-- Kasiyer ince modül koruması (Çalışan, Gider, Veresiye, Tedarikçi Fiyat)
do $$
declare
    rec record;
begin
    for rec in select * from (values
        ('tedarikci_fiyat_gecmisi', 'tedarikci_fiyat'),
        ('calisan', 'calisan'),
        ('calisan_odeme', 'calisan'),
        ('gider_kategorisi', 'gider'),
        ('gider_kaydi', 'gider'),
        ('veresiye_kisi', 'veresiye'),
        ('veresiye_hareket', 'veresiye')
    ) as v(tablo, yetki) loop
        execute format('drop policy if exists "ekmekci_kasa_erisim" on public.%I;', rec.tablo);
        execute format('drop policy if exists "ekmekci_kasa_ince_erisim" on public.%I;', rec.tablo);
        execute format(
            'create policy "ekmekci_kasa_ince_erisim" on public.%I for all to anon, authenticated using (public.ekmekci_personel_yetkili_mi(isletme_id, ''Kasiyer'', %L)) with check (public.ekmekci_personel_yetkili_mi(isletme_id, ''Kasiyer'', %L));',
            rec.tablo, rec.yetki, rec.yetki
        );
    end loop;
end $$;

notify pgrst, 'reload schema';
